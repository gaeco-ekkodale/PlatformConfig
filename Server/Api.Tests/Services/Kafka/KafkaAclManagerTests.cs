// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Confluent.Kafka;
using Confluent.Kafka.Admin;
using NSubstitute;
using Gaeco.PlatformConfig.Api.Core.Options;
using Gaeco.PlatformConfig.Api.Services.Kafka;

namespace Gaeco.PlatformConfig.Api.Tests.Services.Kafka;

/// <summary>What the server asks the broker for: inboxes that are missing, and exactly the ACLs of the registered apps.</summary>
public class KafkaAclManagerTests
{
    private readonly IAdminClient _admin = Substitute.For<IAdminClient>();
    private readonly KafkaAclManager _sut;
    private int _created;

    private List<AclBinding> _brokerAcls = [];
    private List<string> _brokerTopics = [];

    public KafkaAclManagerTests()
    {
        _sut = new KafkaAclManager(new KafkaOptions { Address = "broker:29092" }, () =>
        {
            _created++;
            return _admin;
        });
        Answer(_admin);
    }

    private void Answer(IAdminClient admin)
    {
        admin.DescribeAclsAsync(Arg.Any<AclBindingFilter>(), Arg.Any<DescribeAclsOptions>())
            .Returns(_ => new DescribeAclsResult { AclBindings = _brokerAcls });
        admin.GetMetadata(Arg.Any<TimeSpan>()).Returns(_ => new Metadata(
            [],
            _brokerTopics.Select(topic => new TopicMetadata(topic, [], new Error(ErrorCode.NoError))).ToList(),
            1, "broker"));
    }

    private static KafkaApp App(string clientId, bool inbox = true) => new(clientId, inbox);

    private List<TopicSpecification> CreatedTopics() => _admin.ReceivedCalls()
        .Where(call => call.GetMethodInfo().Name == nameof(IAdminClient.CreateTopicsAsync))
        .SelectMany(call => (IEnumerable<TopicSpecification>)call.GetArguments()[0]!)
        .ToList();

    private List<AclBindingFilter> DeletedAcls() => _admin.ReceivedCalls()
        .Where(call => call.GetMethodInfo().Name == nameof(IAdminClient.DeleteAclsAsync))
        .SelectMany(call => (IEnumerable<AclBindingFilter>)call.GetArguments()[0]!)
        .ToList();

    private List<AclBinding> CreatedAcls() => _admin.ReceivedCalls()
        .Where(call => call.GetMethodInfo().Name == nameof(IAdminClient.CreateAclsAsync))
        .SelectMany(call => (IEnumerable<AclBinding>)call.GetArguments()[0]!)
        .ToList();

    [Fact]
    public async Task Reconcile_CreatesTheMissingInboxesWithTheRoutersSettings()
    {
        _brokerTopics = ["ekkodale.gaeco.graph.inbox.core-access"];

        await _sut.ReconcileAsync(() => [App("core-access"), App("core-instance"), App("core-event-router"), App("map-client")]);

        var inbox = Assert.Single(CreatedTopics());
        Assert.Equal("ekkodale.gaeco.graph.inbox.core-instance", inbox.Name);
        Assert.Equal(1, inbox.NumPartitions);
        Assert.Equal("delete", inbox.Configs["cleanup.policy"]);
        Assert.Equal("604800000", inbox.Configs["retention.ms"]);
    }

    [Fact]
    public async Task Reconcile_LeavesExistingTopicsAlone_AndNeverDeletesOne()
    {
        _brokerTopics = ["ekkodale.gaeco.graph.inbox.core-access", "ekkodale.gaeco.graph.inbox.app-removed"];

        await _sut.ReconcileAsync(() => [App("core-access")]);

        Assert.Empty(CreatedTopics());
        await _admin.DidNotReceiveWithAnyArgs().DeleteTopicsAsync(default!, default);
        await _admin.DidNotReceiveWithAnyArgs().CreatePartitionsAsync(default!, default);
        await _admin.DidNotReceiveWithAnyArgs().AlterConfigsAsync(default!, default);
        await _admin.DidNotReceiveWithAnyArgs().IncrementalAlterConfigsAsync(default!, default);
    }

    /// <summary>Another server (or a retry) created the inbox in between: that is fine.</summary>
    [Fact]
    public async Task Reconcile_AcceptsAnInboxCreatedMeanwhile()
    {
        _admin.CreateTopicsAsync(Arg.Any<IEnumerable<TopicSpecification>>(), Arg.Any<CreateTopicsOptions>())
            .Returns(Task.FromException(new CreateTopicsException(
            [
                new CreateTopicReport { Topic = "ekkodale.gaeco.graph.inbox.core-access", Error = new Error(ErrorCode.TopicAlreadyExists) },
            ])));

        await _sut.ReconcileAsync(() => [App("core-access")]);

        Assert.Single(CreatedTopics());
    }

    [Fact]
    public async Task Reconcile_RevokesTheRightsOfAppsNoLongerRegistered_AndRightsGivenToEveryone()
    {
        var everyone = new AclBinding
        {
            Pattern = new ResourcePattern { Type = ResourceType.Topic, Name = "ekkodale.gaeco.", ResourcePatternType = ResourcePatternType.Prefixed },
            Entry = new AccessControlEntry { Principal = "User:*", Host = "*", Operation = AclOperation.Read, PermissionType = AclPermissionType.Allow },
        };
        _brokerAcls = [.. KafkaAppAcls.ForApps([App("core-access"), App("app-removed")]), everyone];

        await _sut.ReconcileAsync(() => [App("core-access")]);

        // Its own rights, everyone's read on its topics, and the broad read nobody should have.
        var revoked = DeletedAcls();
        Assert.Equal(KafkaAppAcls.ForApp(App("app-removed")).Count + 3 + 1, revoked.Count);
        Assert.All(revoked, filter => Assert.Contains(filter.EntryFilter.Principal, new[] { "User:app-removed", "User:*" }));
        Assert.All(revoked.Where(filter => filter.EntryFilter.Principal == "User:*"),
            filter => Assert.Contains(filter.PatternFilter.Name, new[] { "ekkodale.gaeco.app-removed.", "ekkodale.gaeco." }));
        Assert.Empty(CreatedAcls());
        await _admin.Received(1).DescribeAclsAsync(
            Arg.Is<AclBindingFilter>(f => f.EntryFilter.Principal == null), Arg.Any<DescribeAclsOptions>());
    }

    [Fact]
    public async Task Reconcile_IsIdempotent()
    {
        _brokerAcls = [.. KafkaAppAcls.ForApps([App("core-access"), App("core-event-router")])];
        _brokerTopics = ["ekkodale.gaeco.graph.inbox.core-access"];

        await _sut.ReconcileAsync(() => [App("core-access"), App("core-event-router")]);

        Assert.Empty(CreatedTopics());
        Assert.Empty(DeletedAcls());
        Assert.Empty(CreatedAcls());
    }

    /// <summary>An inbox only for an app that declares one; an inbox it had stays, without its rights.</summary>
    [Fact]
    public async Task Reconcile_CreatesNoInboxForAnAppWithout_AndRevokesTheRightsOnTheOldOne()
    {
        _brokerAcls = [.. KafkaAppAcls.ForApp(App("core-access"))];
        _brokerTopics = ["ekkodale.gaeco.graph.inbox.core-access"];

        await _sut.ReconcileAsync(() => [App("core-access", inbox: false), App("app-new", inbox: false)]);

        Assert.Empty(CreatedTopics());
        await _admin.DidNotReceiveWithAnyArgs().DeleteTopicsAsync(default!, default);
        var revoked = DeletedAcls();
        Assert.All(revoked, filter => Assert.Equal("ekkodale.gaeco.graph.inbox.core-access", filter.PatternFilter.Name));
        Assert.Equal([AclOperation.Write, AclOperation.Read], revoked.Select(filter => filter.EntryFilter.Operation));
        Assert.DoesNotContain(CreatedAcls(), b => b.Pattern.Name.StartsWith(KafkaAppAcls.InboxPrefix));
    }

    /// <summary>The admin client lives for one reconciliation: no connection to the broker in between.</summary>
    [Fact]
    public async Task Reconcile_OpensAnAdminClient_AndClosesItAfterwards()
    {
        await _sut.ReconcileAsync(() => [App("core-access")]);

        Assert.Equal(1, _created);
        _admin.Received(1).Dispose();

        await _sut.ReconcileAsync(() => [App("core-access")]);

        Assert.Equal(2, _created);
        _admin.Received(2).Dispose();
    }

    [Fact]
    public async Task Reconcile_ClosesTheAdminClient_WhenTheBrokerFails()
    {
        _admin.DescribeAclsAsync(Arg.Any<AclBindingFilter>(), Arg.Any<DescribeAclsOptions>())
            .Returns(Task.FromException<DescribeAclsResult>(new KafkaException(ErrorCode.Local_TimedOut)));

        await Assert.ThrowsAsync<KafkaException>(() => _sut.ReconcileAsync(() => [App("core-access", inbox: false)]));

        _admin.Received(1).Dispose();
    }

    /// <summary>Many registrations at once: one admin client at a time, each closed after its reconciliation.</summary>
    [Fact]
    public async Task ParallelReconciliations_OpenOneAdminClientAtATime()
    {
        var open = 0;
        var mostOpen = 0;
        var created = 0;
        var sut = new KafkaAclManager(new KafkaOptions { Address = "broker:29092" }, () =>
        {
            var admin = Substitute.For<IAdminClient>();
            Answer(admin);
            admin.DescribeAclsAsync(Arg.Any<AclBindingFilter>(), Arg.Any<DescribeAclsOptions>()).Returns(async _ =>
            {
                await Task.Delay(5);
                return new DescribeAclsResult { AclBindings = [] };
            });
            admin.When(a => a.Dispose()).Do(_ => Interlocked.Decrement(ref open));
            Interlocked.Increment(ref created);
            var now = Interlocked.Increment(ref open);
            lock (this)
                mostOpen = Math.Max(mostOpen, now);
            return admin;
        });

        await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => Task.Run(() => sut.ReconcileAsync(() => [App("core-access")]))));

        Assert.Equal(10, created);
        Assert.Equal(1, mostOpen);
        Assert.Equal(0, open);
    }

    [Fact]
    public void CreateConfig_LogsInWithTheServersKeycloakClient()
    {
        var config = KafkaAclManager.CreateConfig(
            new KafkaOptions { Address = "broker:29092", TokenEndpoint = "http://keycloak-server:8080/realms/gaeco/protocol/openid-connect/token" },
            new KeycloakOptions { Host = "https://keycloak", Realm = "gaeco", ClientId = "core-platform-config", ClientSecret = "secret" });

        Assert.Equal(SecurityProtocol.SaslPlaintext, config.SecurityProtocol);
        Assert.Equal(SaslMechanism.OAuthBearer, config.SaslMechanism);
        Assert.Equal(SaslOauthbearerMethod.Oidc, config.SaslOauthbearerMethod);
        Assert.Equal(("core-platform-config", "secret", "http://keycloak-server:8080/realms/gaeco/protocol/openid-connect/token", "kafka"),
            (config.SaslOauthbearerClientId, config.SaslOauthbearerClientSecret, config.SaslOauthbearerTokenEndpointUrl, config.SaslOauthbearerScope));
    }

    [Fact]
    public void CreateConfig_WithoutTokenEndpoint_UsesTheKeycloakHost()
    {
        var config = KafkaAclManager.CreateConfig(
            new KafkaOptions { Address = "broker:29092" },
            new KeycloakOptions { Host = "https://keycloak", Realm = "gaeco", ClientId = "core-platform-config", ClientSecret = "secret" });

        Assert.Equal("https://keycloak/realms/gaeco/protocol/openid-connect/token", config.SaslOauthbearerTokenEndpointUrl);
    }
}
