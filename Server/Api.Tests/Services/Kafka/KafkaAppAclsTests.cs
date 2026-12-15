// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Confluent.Kafka.Admin;
using Gaeco.PlatformConfig.Api.Services.Kafka;

namespace Gaeco.PlatformConfig.Api.Tests.Services.Kafka;

/// <summary>
/// The rights decide which app may write which topic; the tests pin the ACL table of the event contract.
/// </summary>
public class KafkaAppAclsTests
{
    private static readonly Guid UseCase1 = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid UseCase2 = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private static IEnumerable<string> Describe(IEnumerable<AclBinding> bindings) => bindings.Select(b =>
        $"{b.Entry.Principal} {b.Entry.Operation} {TypeName(b.Pattern.Type)} {b.Pattern.ResourcePatternType} {b.Pattern.Name}");

    private static string TypeName(ResourceType type) =>
        type == KafkaAppAcls.TransactionalId ? "TransactionalId" : type.ToString();

    [Fact]
    public void ForApp_GrantsExactlyTheRightsOfTheContract()
    {
        Assert.Equal(
        [
            "User:app-raumbuch Write Topic Literal ekkodale.gaeco.graph.inbox.app-raumbuch",
            "User:app-raumbuch Read Topic Literal ekkodale.gaeco.graph.inbox.app-raumbuch",
            "User:app-raumbuch Create Topic Prefixed ekkodale.gaeco.app-raumbuch.",
            "User:app-raumbuch Write Topic Prefixed ekkodale.gaeco.app-raumbuch.",
            "User:app-raumbuch Describe Topic Prefixed ekkodale.gaeco.app-raumbuch.",
            "User:app-raumbuch DescribeConfigs Topic Prefixed ekkodale.gaeco.app-raumbuch.",
            "User:app-raumbuch AlterConfigs Topic Prefixed ekkodale.gaeco.app-raumbuch.",
            "User:app-raumbuch Write TransactionalId Prefixed app-raumbuch.",
            "User:app-raumbuch Describe TransactionalId Prefixed app-raumbuch.",
            "User:app-raumbuch Read Group Prefixed app-raumbuch.",
            "User:app-raumbuch Describe Group Prefixed app-raumbuch.",
            $"User:app-raumbuch Read Topic Prefixed ekkodale.gaeco.graph.public.{UseCase1}.",
            $"User:app-raumbuch Describe Topic Prefixed ekkodale.gaeco.graph.public.{UseCase1}.",
            $"User:app-raumbuch DescribeConfigs Topic Prefixed ekkodale.gaeco.graph.public.{UseCase1}.",
            $"User:app-raumbuch Read Topic Prefixed ekkodale.gaeco.graph.public.{UseCase2}.",
            $"User:app-raumbuch Describe Topic Prefixed ekkodale.gaeco.graph.public.{UseCase2}.",
            $"User:app-raumbuch DescribeConfigs Topic Prefixed ekkodale.gaeco.graph.public.{UseCase2}.",
        ], Describe(KafkaAppAcls.ForApp(new KafkaApp("app-raumbuch", true) { UseCases = UseCaseGrant.Of([UseCase2, UseCase1]) })));
    }

    /// <summary>An app with all use cases reads every state topic, also those of use cases created later.</summary>
    [Fact]
    public void ForApp_GrantsEveryStateTopic_ForAllUseCases()
    {
        var reads = KafkaAppAcls.ForApp(new KafkaApp("core-instance", true) { UseCases = UseCaseGrant.Everything })
            .Where(b => b.Pattern.Name.StartsWith(KafkaAppAcls.StatePrefix));

        Assert.Equal(
        [
            "User:core-instance Read Topic Prefixed ekkodale.gaeco.graph.public.",
            "User:core-instance Describe Topic Prefixed ekkodale.gaeco.graph.public.",
            "User:core-instance DescribeConfigs Topic Prefixed ekkodale.gaeco.graph.public.",
        ], Describe(reads));
    }

    /// <summary>Without a use case an app reads no state topic.</summary>
    [Fact]
    public void ForApp_GrantsNoStateTopic_WithoutAUseCase() =>
        Assert.DoesNotContain(KafkaAppAcls.ForApp(new KafkaApp("app-raumbuch", true)), b => b.Pattern.Name.StartsWith(KafkaAppAcls.StatePrefix));

    /// <summary>
    /// Everyone reads the topics of every module with Kafka access, once and not per module; never those under
    /// <c>graph</c>.
    /// </summary>
    [Fact]
    public void ForApps_GrantsEveryoneReadOnTheTopicsOfEachApp()
    {
        var everyone = KafkaAppAcls.ForApps(
            [new KafkaApp("core-use-case", false), new KafkaApp("core-access", true), new KafkaApp("core-access", false), new KafkaApp("core-graph", true)])
            .Where(b => b.Entry.Principal == KafkaAppAcls.Everyone);

        Assert.Equal(
        [
            "User:* Read Topic Prefixed ekkodale.gaeco.core-access.",
            "User:* Describe Topic Prefixed ekkodale.gaeco.core-access.",
            "User:* DescribeConfigs Topic Prefixed ekkodale.gaeco.core-access.",
            "User:* Read Topic Prefixed ekkodale.gaeco.core-use-case.",
            "User:* Describe Topic Prefixed ekkodale.gaeco.core-use-case.",
            "User:* DescribeConfigs Topic Prefixed ekkodale.gaeco.core-use-case.",
        ], Describe(everyone));
    }

    /// <summary>
    /// The router owns and reads every state topic whatever it is assigned, reads the inboxes and keeps their
    /// settings; it neither creates nor writes an inbox, may see every consumer group and the ACLs of the cluster.
    /// </summary>
    [Fact]
    public void ForApp_GivesTheEventRouterTheStateTopicsTheInboxSettingsAndEveryGroupToObserve()
    {
        Assert.Equal(
        [
            "User:core-event-router Create Topic Prefixed ekkodale.gaeco.core-event-router.",
            "User:core-event-router Write Topic Prefixed ekkodale.gaeco.core-event-router.",
            "User:core-event-router Describe Topic Prefixed ekkodale.gaeco.core-event-router.",
            "User:core-event-router DescribeConfigs Topic Prefixed ekkodale.gaeco.core-event-router.",
            "User:core-event-router AlterConfigs Topic Prefixed ekkodale.gaeco.core-event-router.",
            "User:core-event-router Create Topic Prefixed ekkodale.gaeco.graph.public.",
            "User:core-event-router Write Topic Prefixed ekkodale.gaeco.graph.public.",
            "User:core-event-router Describe Topic Prefixed ekkodale.gaeco.graph.public.",
            "User:core-event-router DescribeConfigs Topic Prefixed ekkodale.gaeco.graph.public.",
            "User:core-event-router AlterConfigs Topic Prefixed ekkodale.gaeco.graph.public.",
            "User:core-event-router Read Topic Prefixed ekkodale.gaeco.graph.public.",
            "User:core-event-router Describe Topic Prefixed ekkodale.gaeco.graph.inbox.",
            "User:core-event-router DescribeConfigs Topic Prefixed ekkodale.gaeco.graph.inbox.",
            "User:core-event-router AlterConfigs Topic Prefixed ekkodale.gaeco.graph.inbox.",
            "User:core-event-router Read Topic Prefixed ekkodale.gaeco.graph.inbox.",
            "User:core-event-router Write TransactionalId Prefixed core-event-router.",
            "User:core-event-router Describe TransactionalId Prefixed core-event-router.",
            "User:core-event-router Read Group Prefixed core-event-router.",
            "User:core-event-router Describe Group Prefixed core-event-router.",
            "User:core-event-router Describe Group Literal *",
            "User:core-event-router Describe Broker Literal kafka-cluster",
        ], Describe(KafkaAppAcls.ForApp(new KafkaApp("core-event-router", true) { UseCases = UseCaseGrant.Of([UseCase1]) })));
    }

    /// <summary>
    /// Without a use case an app writes and reads its own inbox only: it neither creates nor configures it, nor
    /// touches the state topics or the inboxes of others; neither does everyone.
    /// </summary>
    [Fact]
    public void ForApp_GivesAnAppNoRightOnTheGraphTopicsButItsInbox()
    {
        var graph = KafkaAppAcls.ForApp(new KafkaApp("core-instance", true)).Where(b => b.Pattern.Name.StartsWith("ekkodale.gaeco.graph.")).ToList();

        Assert.Equal([AclOperation.Write, AclOperation.Read], graph.Select(b => b.Entry.Operation));
        Assert.All(graph, binding =>
        {
            Assert.Equal(ResourcePatternType.Literal, binding.Pattern.ResourcePatternType);
            Assert.Equal("ekkodale.gaeco.graph.inbox.core-instance", binding.Pattern.Name);
        });
        Assert.DoesNotContain(KafkaAppAcls.ForApp(new KafkaApp("core-access", true)), b => b.Pattern.Name == "*");
        Assert.DoesNotContain(KafkaAppAcls.ForApps([new KafkaApp("core-access", true), new KafkaApp("core-event-router", true)]),
            b => b.Entry.Principal == KafkaAppAcls.Everyone
                && (b.Pattern.Name.StartsWith("ekkodale.gaeco.graph.") || b.Entry.Operation is not (AclOperation.Read or AclOperation.Describe or AclOperation.DescribeConfigs)));
    }

    [Fact]
    public void ForApp_NeverGrantsDeleteOrAll() =>
        Assert.DoesNotContain(KafkaAppAcls.ForApps([new KafkaApp("core-access", true), new KafkaApp("core-event-router", true)]),
            b => b.Entry.Operation is AclOperation.Delete or AclOperation.All or AclOperation.Alter);

    /// <summary>
    /// Only <c>core-&lt;slug&gt;</c> and <c>app-&lt;slug&gt;</c> get rights, so <c>access</c> cannot share those of
    /// <c>core-access</c>; a dot would reach into another module's topics or groups; <c>graph</c> is the router's
    /// namespace, <c>debug</c> the PluginHost's.
    /// </summary>
    [Theory]
    [InlineData("access")]
    [InlineData("map-client")]
    [InlineData("tools-app-registry")]
    [InlineData("app-")]
    [InlineData("core-")]
    [InlineData("app-access.public")]
    [InlineData("core-access.public")]
    [InlineData("app-Access")]
    [InlineData("core-1access")]
    [InlineData("core-access-")]
    [InlineData("core--access")]
    [InlineData("app-graph")]
    [InlineData("core-graph")]
    [InlineData("app-debug")]
    [InlineData("core-debug")]
    public void ForApp_GrantsNothing_ToNamesThatWouldCollide(string clientId)
    {
        Assert.Empty(KafkaAppAcls.ForApp(new KafkaApp(clientId, true)));
        Assert.Null(KafkaAppAcls.InboxTopic(clientId));
    }

    [Fact]
    public void ForApp_GrantsNoInbox_WhenTheAppHasNone()
    {
        var bindings = KafkaAppAcls.ForApp(new KafkaApp("app-raumbuch", Inbox: false));

        Assert.DoesNotContain(bindings, b => b.Pattern.Name.StartsWith(KafkaAppAcls.InboxPrefix));
        Assert.Equal(KafkaAppAcls.ForApp(new KafkaApp("app-raumbuch", true)).Count - 2, bindings.Count);
        Assert.Null(KafkaAppAcls.InboxTopic(new KafkaApp("app-raumbuch", Inbox: false)));
    }

    [Fact]
    public void InboxTopic_IsTheClientIdUnderTheRoutersInboxPrefix()
    {
        Assert.Equal("ekkodale.gaeco.graph.inbox.app-excel-import", KafkaAppAcls.InboxTopic("app-excel-import"));
        Assert.Equal("ekkodale.gaeco.graph.inbox.app-room-booking", KafkaAppAcls.InboxTopic("app-room-booking"));
        Assert.Equal("ekkodale.gaeco.graph.inbox.core-use-case", KafkaAppAcls.InboxTopic("core-use-case"));
        Assert.Null(KafkaAppAcls.InboxTopic("core-event-router"));
    }

    [Theory]
    [InlineData("core-use-case")]
    [InlineData("core-plugin-host-server")]
    [InlineData("app-room-booking")]
    [InlineData("app-orchestrator")]
    [InlineData("app-a1-b2")]
    public void IsModuleId_AcceptsTheModuleForm(string clientId) =>
        Assert.True(KafkaAppAcls.IsModuleId(clientId));

    /// <summary>Topics, inbox, groups and transactional ids of a module all carry its whole client id.</summary>
    [Fact]
    public void ForApp_NamesEverythingAfterTheClientId() =>
        Assert.Equal(
        [
            "User:core-use-case Write Topic Literal ekkodale.gaeco.graph.inbox.core-use-case",
            "User:core-use-case Read Topic Literal ekkodale.gaeco.graph.inbox.core-use-case",
            "User:core-use-case Create Topic Prefixed ekkodale.gaeco.core-use-case.",
            "User:core-use-case Write Topic Prefixed ekkodale.gaeco.core-use-case.",
            "User:core-use-case Describe Topic Prefixed ekkodale.gaeco.core-use-case.",
            "User:core-use-case DescribeConfigs Topic Prefixed ekkodale.gaeco.core-use-case.",
            "User:core-use-case AlterConfigs Topic Prefixed ekkodale.gaeco.core-use-case.",
            "User:core-use-case Write TransactionalId Prefixed core-use-case.",
            "User:core-use-case Describe TransactionalId Prefixed core-use-case.",
            "User:core-use-case Read Group Prefixed core-use-case.",
            "User:core-use-case Describe Group Prefixed core-use-case.",
        ], Describe(KafkaAppAcls.ForApp(new KafkaApp("core-use-case", true))));

    /// <summary>
    /// A third-party app with the slug of a core module gets nothing under the core module's topics or inbox, beyond
    /// the read everyone has on its topics.
    /// </summary>
    [Fact]
    public void ForApp_GivesAnAppWithTheSlugOfACoreModuleNoRightOnItsTopicsOrInbox()
    {
        var bindings = KafkaAppAcls.ForApps(
            [new KafkaApp("app-use-case", true) { UseCases = UseCaseGrant.Everything }, new KafkaApp("core-use-case", true)]);

        var own = bindings.Where(b => b.Entry.Principal == "User:app-use-case").ToList();
        Assert.DoesNotContain(own, b => b.Pattern.Name.StartsWith("ekkodale.gaeco.core-use-case"));
        Assert.DoesNotContain(own, b => b.Pattern.Name == "ekkodale.gaeco.graph.inbox.core-use-case");
        Assert.Contains(own, b => b.Pattern.Name == "ekkodale.gaeco.app-use-case." && b.Entry.Operation == AclOperation.Write);
        Assert.Equal("ekkodale.gaeco.graph.inbox.app-use-case", KafkaAppAcls.InboxTopic("app-use-case"));
        Assert.All(bindings.Where(b => b.Pattern.Name.StartsWith("ekkodale.gaeco.core-use-case.") && b.Entry.Principal != "User:core-use-case"),
            b => Assert.True(b.Entry.Principal == KafkaAppAcls.Everyone
                && b.Entry.Operation is AclOperation.Read or AclOperation.Describe or AclOperation.DescribeConfigs));
    }

    [Fact]
    public void Surplus_IsWhatTheBrokerHasButNoRegisteredAppShouldHave()
    {
        var former = KafkaAppAcls.ForApps([new KafkaApp("core-access", true), new KafkaApp("app-removed", true)]);
        var now = KafkaAppAcls.ForApps([new KafkaApp("core-access", true)]);

        var surplus = KafkaAppAcls.Surplus(former, now);

        // Its own rights, and everyone's read on its topics.
        Assert.Equal(KafkaAppAcls.ForApp(new KafkaApp("app-removed", true)).Count + 3, surplus.Count);
        Assert.All(surplus, b => Assert.True(b.Entry.Principal == "User:app-removed" || b.Pattern.Name == "ekkodale.gaeco.app-removed."));
        Assert.Empty(KafkaAppAcls.Surplus(now, now));
    }

    [Fact]
    public void Missing_IsWhatTheBrokerLacks()
    {
        var desired = KafkaAppAcls.ForApps([new KafkaApp("core-access", true), new KafkaApp("app-new", true)]);

        var missing = KafkaAppAcls.Missing(KafkaAppAcls.ForApps([new KafkaApp("core-access", true)]), desired);

        Assert.All(missing, b => Assert.True(b.Entry.Principal == "User:app-new" || b.Pattern.Name == "ekkodale.gaeco.app-new."));
        Assert.Empty(KafkaAppAcls.Missing(desired, desired));
    }
}
