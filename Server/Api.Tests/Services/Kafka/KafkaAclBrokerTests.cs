// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Net;
using System.Net.Sockets;
using Confluent.Kafka;
using Confluent.Kafka.Admin;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Gaeco.PlatformConfig.Api.Core.Options;
using Gaeco.PlatformConfig.Api.Services.Kafka;

namespace Gaeco.PlatformConfig.Api.Tests.Services.Kafka;

/// <summary>
/// A broker that checks ACLs, as the platform's (same image): SASL/PLAIN instead of the Keycloak login,
/// so the principal is the user name. <see cref="AdminUser"/> is super user, like the server.
/// Skipped without Docker.
/// </summary>
public sealed class AclKafkaFixture : IAsyncLifetime
{
    public const string AdminUser = "admin";
    public const string Password = "test-password";
    public static readonly string[] Apps = ["app-raumbuch", "core-event-router"];

    private IContainer? _kafka;
    private string _address = string.Empty;

    /// <summary>Why the tests are skipped, or null.</summary>
    public string? SkipReason { get; private set; }

    public async ValueTask InitializeAsync()
    {
        var users = string.Join(' ', Apps.Prepend(AdminUser).Select(user => $"user_{user}=\"{Password}\""));
        // The broker advertises the host port, so it is fixed before the start.
        var port = FreePort();
        try
        {
            _kafka = new ContainerBuilder("apache/kafka:4.3.1")
                .WithPortBinding(port, 9092)
                .WithEnvironment("KAFKA_NODE_ID", "1")
                .WithEnvironment("KAFKA_PROCESS_ROLES", "broker,controller")
                .WithEnvironment("KAFKA_CONTROLLER_QUORUM_VOTERS", "1@localhost:9093")
                .WithEnvironment("KAFKA_CONTROLLER_LISTENER_NAMES", "CONTROLLER")
                // SASL for the tests; the broker's own listeners are plain and ANONYMOUS, a super user.
                .WithEnvironment("KAFKA_LISTENERS", "SASL://0.0.0.0:9092,CONTROLLER://localhost:9093,LOCAL://localhost:9094")
                .WithEnvironment("KAFKA_ADVERTISED_LISTENERS", $"SASL://localhost:{port},LOCAL://localhost:9094")
                .WithEnvironment("KAFKA_LISTENER_SECURITY_PROTOCOL_MAP", "SASL:SASL_PLAINTEXT,CONTROLLER:PLAINTEXT,LOCAL:PLAINTEXT")
                .WithEnvironment("KAFKA_INTER_BROKER_LISTENER_NAME", "LOCAL")
                .WithEnvironment("KAFKA_SASL_ENABLED_MECHANISMS", "PLAIN")
                .WithEnvironment("KAFKA_LISTENER_NAME_SASL_PLAIN_SASL_JAAS_CONFIG",
                    $"org.apache.kafka.common.security.plain.PlainLoginModule required {users};")
                .WithEnvironment("KAFKA_AUTHORIZER_CLASS_NAME", "org.apache.kafka.metadata.authorizer.StandardAuthorizer")
                .WithEnvironment("KAFKA_ALLOW_EVERYONE_IF_NO_ACL_FOUND", "false")
                .WithEnvironment("KAFKA_SUPER_USERS", $"User:ANONYMOUS;User:{AdminUser}")
                .WithEnvironment("KAFKA_OFFSETS_TOPIC_REPLICATION_FACTOR", "1")
                .WithEnvironment("KAFKA_TRANSACTION_STATE_LOG_REPLICATION_FACTOR", "1")
                .WithEnvironment("KAFKA_TRANSACTION_STATE_LOG_MIN_ISR", "1")
                .WithEnvironment("KAFKA_GROUP_INITIAL_REBALANCE_DELAY_MS", "0")
                .WithEnvironment("KAFKA_HEAP_OPTS", "-Xmx256m -Xms128m")
                .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Kafka Server started"))
                .Build();
            await _kafka.StartAsync();
            _address = $"localhost:{port}";
        }
        catch (DockerUnavailableException exception)
        {
            SkipReason = $"Docker is not available: {exception.Message}";
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_kafka is not null)
            await _kafka.DisposeAsync();
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    public T Login<T>(T config, string user) where T : ClientConfig
    {
        config.BootstrapServers = _address;
        config.SecurityProtocol = SecurityProtocol.SaslPlaintext;
        config.SaslMechanism = SaslMechanism.Plain;
        config.SaslUsername = user;
        config.SaslPassword = Password;
        config.SocketTimeoutMs = 10_000;
        return config;
    }

    public IAdminClient Admin(string user) => new AdminClientBuilder(Login(new AdminClientConfig(), user)).Build();

    public KafkaAclManager Manager() => new(new KafkaOptions { Address = _address }, () => Admin(AdminUser));
}

/// <summary>
/// The ACLs of the server on a broker that enforces them: what an app and the router may do,
/// and what they may not (event contract, sections 2 and 3).
/// </summary>
public sealed class KafkaAclBrokerTests(AclKafkaFixture kafka) : IClassFixture<AclKafkaFixture>
{
    private const string Inbox = "ekkodale.gaeco.graph.inbox.app-raumbuch";
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(30);

    private void Skip() => Assert.SkipWhen(kafka.SkipReason is not null, kafka.SkipReason ?? string.Empty);

    private async Task ReconcileAsync()
    {
        await kafka.Manager().ReconcileAsync(() => AclKafkaFixture.Apps.Select(app => new KafkaApp(app, Inbox: true)).ToList());
    }

    private static Message<string, string> Message() => new() { Key = "source", Value = "{}" };

    private IProducer<string, string> TransactionalProducer(string user, string transactionalId) =>
        new ProducerBuilder<string, string>(kafka.Login(new ProducerConfig
        {
            TransactionalId = transactionalId,
            MessageTimeoutMs = 10_000,
        }, user)).Build();

    private async Task ProduceInTransactionAsync(string user, string transactionalId, string topic)
    {
        using var producer = TransactionalProducer(user, transactionalId);
        producer.InitTransactions(Wait);
        producer.BeginTransaction();
        await producer.ProduceAsync(topic, Message());
        producer.CommitTransaction(Wait);
    }

    [Fact]
    public async Task Reconcile_CreatesTheInboxWithTheRoutersSettings_AndSetsExactlyTheAclsOfTheApps()
    {
        Skip();
        using var admin = kafka.Admin(AclKafkaFixture.AdminUser);
        var everyone = new AclBinding
        {
            Pattern = new ResourcePattern { Type = ResourceType.Topic, Name = "ekkodale.gaeco.", ResourcePatternType = ResourcePatternType.Prefixed },
            Entry = new AccessControlEntry { Principal = "User:*", Host = "*", Operation = AclOperation.Read, PermissionType = AclPermissionType.Allow },
        };
        await admin.CreateAclsAsync([everyone]);

        await ReconcileAsync();
        await ReconcileAsync();

        var topic = Assert.Single(admin.GetMetadata(Inbox, Wait).Topics);
        Assert.Single(topic.Partitions);
        var configs = (await admin.DescribeConfigsAsync([new ConfigResource { Type = ResourceType.Topic, Name = Inbox }])).Single().Entries;
        Assert.Equal("delete", configs["cleanup.policy"].Value);
        Assert.Equal("604800000", configs["retention.ms"].Value);

        var acls = (await admin.DescribeAclsAsync(new AclBindingFilter
        {
            PatternFilter = new ResourcePatternFilter { Type = ResourceType.Any, ResourcePatternType = ResourcePatternType.Any },
            EntryFilter = new AccessControlEntryFilter { Operation = AclOperation.Any, PermissionType = AclPermissionType.Any },
        })).AclBindings;
        var desired = KafkaAppAcls.ForApps(AclKafkaFixture.Apps.Select(app => new KafkaApp(app, Inbox: true)));
        Assert.Empty(KafkaAppAcls.Surplus(acls, desired));
        Assert.Empty(KafkaAppAcls.Missing(acls, desired));
        Assert.Contains(acls, b => b.Pattern.Type == KafkaAppAcls.TransactionalId && b.Pattern.Name == "app-raumbuch.");
    }

    [Fact]
    public async Task AnApp_WritesItsInboxInATransaction_AndReadsItInItsOwnGroup()
    {
        Skip();
        await ReconcileAsync();

        await ProduceInTransactionAsync("app-raumbuch", "app-raumbuch.inbox", Inbox);

        using var consumer = new ConsumerBuilder<string, string>(kafka.Login(new ConsumerConfig
        {
            GroupId = "app-raumbuch.state",
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false,
            IsolationLevel = IsolationLevel.ReadCommitted,
        }, "app-raumbuch")).Build();
        consumer.Subscribe(Inbox);
        var result = consumer.Consume(Wait);
        Assert.NotNull(result);
        consumer.Commit(result);
        consumer.Close();
    }

    [Fact]
    public async Task AnApp_GetsNoTransactionalIdOfAnother()
    {
        Skip();
        await ReconcileAsync();

        using var producer = TransactionalProducer("app-raumbuch", "core-event-router.state");
        var exception = Assert.ThrowsAny<KafkaException>(() => producer.InitTransactions(Wait));
        Assert.Equal(ErrorCode.TransactionalIdAuthorizationFailed, exception.Error.Code);
    }

    [Fact]
    public async Task AnApp_CreatesItsOwnTopics_ButNeitherCreatesNorConfiguresAnInbox()
    {
        Skip();
        await ReconcileAsync();
        using var app = kafka.Admin("app-raumbuch");

        await app.CreateTopicsAsync([new TopicSpecification { Name = "ekkodale.gaeco.app-raumbuch.rooms", NumPartitions = 1, ReplicationFactor = 1 }]);

        var create = await Assert.ThrowsAsync<CreateTopicsException>(() => app.CreateTopicsAsync(
            [new TopicSpecification { Name = "ekkodale.gaeco.graph.inbox.app-other", NumPartitions = 1, ReplicationFactor = 1 }]));
        Assert.Equal(ErrorCode.TopicAuthorizationFailed, create.Results.Single().Error.Code);

        var alter = await Assert.ThrowsAsync<IncrementalAlterConfigsException>(() => app.IncrementalAlterConfigsAsync(RetentionOf(Inbox, "1000")));
        Assert.Equal(ErrorCode.TopicAuthorizationFailed, alter.Results.Single().Error.Code);
    }

    [Fact]
    public async Task TheRouter_CorrectsAnInbox_AndWritesItsStateTopicsInATransaction_ButNoInbox()
    {
        Skip();
        await ReconcileAsync();
        using var router = kafka.Admin("core-event-router");
        const string state = "ekkodale.gaeco.graph.public.usecase1.current";

        await router.IncrementalAlterConfigsAsync(RetentionOf(Inbox, "604800000"));
        await router.CreateTopicsAsync([new TopicSpecification { Name = state, NumPartitions = 1, ReplicationFactor = 1 }]);
        await ProduceInTransactionAsync("core-event-router", "core-event-router.state", state);

        using var producer = new ProducerBuilder<string, string>(kafka.Login(new ProducerConfig { MessageTimeoutMs = 10_000 }, "core-event-router")).Build();
        var produce = await Assert.ThrowsAsync<ProduceException<string, string>>(() => producer.ProduceAsync(Inbox, Message(), TestContext.Current.CancellationToken));
        Assert.Equal(ErrorCode.TopicAuthorizationFailed, produce.Error.Code);
    }

    private static Dictionary<ConfigResource, List<ConfigEntry>> RetentionOf(string topic, string value) => new()
    {
        [new ConfigResource { Type = ResourceType.Topic, Name = topic }] =
            [new ConfigEntry { Name = "retention.ms", Value = value, IncrementalOperation = AlterConfigOpType.Set }],
    };
}
