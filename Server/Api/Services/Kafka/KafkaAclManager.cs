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
using Microsoft.Extensions.Options;
using Gaeco.PlatformConfig.Api.Core.Options;
using Gaeco.PlatformConfig.Api.Services.Interfaces.Kafka;

namespace Gaeco.PlatformConfig.Api.Services.Kafka;

/// <summary>
/// Sets the Kafka rights (ACLs) of the apps, see <see cref="KafkaAppAcls"/>, and creates their inboxes.
/// The server owns every ACL on the broker: a reconciliation removes each one that no registered
/// app should have. It creates missing inboxes and never deletes or reconfigures a topic.
/// Each reconciliation opens its own admin client and closes it at the end, so the server holds no
/// connection to the broker while it has nothing to set.
/// </summary>
public sealed class KafkaAclManager : IKafkaAclManager
{
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(30);

    private readonly KafkaOptions _kafka;
    private readonly Func<IAdminClient> _createAdmin;

    // Two reconciliations must not interleave: the one that read the apps first would remove the rights
    // of an app registered after that. It also keeps at most one admin client open.
    private readonly SemaphoreSlim _lock = new(1, 1);

    public KafkaAclManager(IOptions<KafkaOptions> kafka, IOptions<KeycloakOptions> keycloak, ILogger<KafkaAclManager> logger)
        : this(kafka.Value, () => new AdminClientBuilder(CreateConfig(kafka.Value, keycloak.Value))
            .SetLogHandler((_, message) => KafkaClientLog.Write(logger, message))
            .SetErrorHandler((_, error) => KafkaClientLog.Write(logger, error))
            .Build())
    {
    }

    internal KafkaAclManager(KafkaOptions kafka, Func<IAdminClient> createAdmin)
    {
        _kafka = kafka;
        _createAdmin = createAdmin;
    }

    /// <inheritdoc />
    public bool IsEnabled => !string.IsNullOrWhiteSpace(_kafka.Address);

    /// <inheritdoc />
    public async Task ReconcileAsync(Func<IReadOnlyCollection<KafkaApp>> apps)
    {
        await _lock.WaitAsync();
        try
        {
            var current = apps();
            using var admin = _createAdmin();
            await CreateMissingInboxesAsync(admin, current);
            await SyncAsync(admin, KafkaAppAcls.ForApps(current));
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>The settings of an inbox, which the event router owns (event contract, section 3).</summary>
    internal static TopicSpecification InboxSpecification(string topic) => new()
    {
        Name = topic,
        NumPartitions = 1,
        // The broker's default.replication.factor.
        ReplicationFactor = -1,
        Configs = new Dictionary<string, string>
        {
            ["cleanup.policy"] = "delete",
            ["retention.ms"] = "604800000",
        },
    };

    private static async Task CreateMissingInboxesAsync(IAdminClient admin, IEnumerable<KafkaApp> apps)
    {
        var inboxes = apps.Select(KafkaAppAcls.InboxTopic).OfType<string>().Distinct().ToList();
        if (inboxes.Count == 0)
            return;

        // Broker-wide metadata: asking about one topic could auto-create it with the broker's defaults.
        var existing = admin.GetMetadata(RequestTimeout).Topics
            .Where(topic => topic.Error.Code == ErrorCode.NoError)
            .Select(topic => topic.Topic)
            .ToHashSet();
        var missing = inboxes.Where(inbox => !existing.Contains(inbox)).ToList();
        if (missing.Count == 0)
            return;

        try
        {
            await admin.CreateTopicsAsync(missing.Select(InboxSpecification), new CreateTopicsOptions { RequestTimeout = RequestTimeout });
        }
        catch (CreateTopicsException exception)
            when (exception.Results.All(result => result.Error.Code is ErrorCode.NoError or ErrorCode.TopicAlreadyExists))
        {
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<AclBinding>> MissingAsync(IReadOnlyCollection<KafkaApp> apps)
    {
        if (!IsEnabled)
            return [];

        await _lock.WaitAsync();
        try
        {
            using var admin = _createAdmin();
            return KafkaAppAcls.Missing(await DescribeAllAsync(admin), KafkaAppAcls.ForApps(apps));
        }
        finally
        {
            _lock.Release();
        }
    }

    private static async Task<List<AclBinding>> DescribeAllAsync(IAdminClient admin) =>
        (await admin.DescribeAclsAsync(new AclBindingFilter
        {
            PatternFilter = new ResourcePatternFilter { Type = ResourceType.Any, ResourcePatternType = ResourcePatternType.Any },
            EntryFilter = new AccessControlEntryFilter
            {
                Operation = AclOperation.Any,
                PermissionType = AclPermissionType.Any,
            },
        }, new DescribeAclsOptions { RequestTimeout = RequestTimeout })).AclBindings;

    /// <summary>Makes the ACLs on the broker exactly <paramref name="desired"/>.</summary>
    private static async Task SyncAsync(IAdminClient admin, IReadOnlyList<AclBinding> desired)
    {
        var existing = await DescribeAllAsync(admin);

        var surplus = KafkaAppAcls.Surplus(existing, desired);
        if (surplus.Count > 0)
            await admin.DeleteAclsAsync(surplus.Select(binding => binding.ToFilter()).ToList(), new DeleteAclsOptions { RequestTimeout = RequestTimeout });

        var missing = KafkaAppAcls.Missing(existing, desired);
        if (missing.Count > 0)
            await admin.CreateAclsAsync(missing, new CreateAclsOptions { RequestTimeout = RequestTimeout });
    }

    /// <summary>The server's own login: its Keycloak client, scope "kafka".</summary>
    internal static AdminClientConfig CreateConfig(KafkaOptions kafka, KeycloakOptions keycloak)
    {
        var config = new AdminClientConfig { BootstrapServers = kafka.Address };
        ApplyLogin(config, kafka, keycloak);
        return config;
    }

    /// <summary>Adds the server's own login to a Kafka client: its Keycloak client, scope "kafka".</summary>
    public static void ApplyLogin(ClientConfig config, KafkaOptions kafka, KeycloakOptions keycloak)
    {
        config.SecurityProtocol = SecurityProtocol.SaslPlaintext;
        config.SaslMechanism = SaslMechanism.OAuthBearer;
        config.SaslOauthbearerMethod = SaslOauthbearerMethod.Oidc;
        config.SaslOauthbearerTokenEndpointUrl = string.IsNullOrWhiteSpace(kafka.TokenEndpoint)
            ? $"{keycloak.Host}/realms/{keycloak.Realm}/protocol/openid-connect/token"
            : kafka.TokenEndpoint;
        config.SaslOauthbearerClientId = keycloak.ClientId;
        config.SaslOauthbearerClientSecret = keycloak.ClientSecret;
        config.SaslOauthbearerScope = KafkaLogin.Scope;
    }
}
