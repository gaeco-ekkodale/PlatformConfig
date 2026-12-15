// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Text.RegularExpressions;
using Confluent.Kafka.Admin;

namespace Gaeco.PlatformConfig.Api.Services.Kafka;

/// <summary>
/// The Kafka rights of a module (event contract, section 2). The broker's principal is the module's Keycloak client
/// id, its repo name <c>core-&lt;slug&gt;</c> or <c>app-&lt;slug&gt;</c> (<see cref="IsModuleId"/>); it may contain
/// only <c>a-z</c>, <c>0-9</c> and <c>-</c>, since a dot would reach into the topics or groups of another module.
/// Topics and inbox carry the whole client id, category included, so <c>app-use-case</c> cannot reach the topics of
/// <c>core-use-case</c>.
/// The callers pass modules only (<see cref="KafkaAccess.ModuleIds"/>): a side client <c>&lt;module&gt;-&lt;part&gt;</c>
/// has the same form but gets none of these rights.
/// <list type="bullet">
/// <item>Write and read on its inbox <c>ekkodale.gaeco.graph.inbox.&lt;client id&gt;</c>, which the server creates, when
/// it has one (label <c>app.client.inbox</c>). No module reads the inbox of another.</item>
/// <item>Owner of the topics <c>ekkodale.gaeco.&lt;client id&gt;.*</c>: create, write and configure them.</item>
/// <item>Transactional ids and consumer groups <c>&lt;client id&gt;.*</c>.</item>
/// <item>Read on the state topics of the use cases assigned to it (<see cref="KafkaApp.UseCases"/>):
/// <c>ekkodale.gaeco.graph.public.&lt;useCaseId&gt;.*</c> each, or <c>ekkodale.gaeco.graph.public.*</c> for all.</item>
/// </list>
/// Once for everyone (<c>User:*</c>): read on the topics <c>ekkodale.gaeco.&lt;client id&gt;.*</c> of every module with
/// Kafka access (data mesh: published data products are public). The inboxes and state topics lie under
/// <c>graph</c>, which no module id can be, so they stay out of it. Every read right comes with the topic's settings:
/// a reader compares its position with the topic's <c>delete.retention.ms</c>.
/// The event router (<see cref="EventRouterClientId"/>) has no inbox. It also owns the state topics
/// <c>ekkodale.gaeco.graph.public.*</c> and reads all of them, reads and configures every inbox, may see every
/// consumer group and the ACLs of the cluster.
/// Other client ids, and those with one of the <see cref="ReservedSlugs"/>, get no rights.
/// </summary>
public static partial class KafkaAppAcls
{
    public const string TopicRoot = "ekkodale.gaeco.";
    public const string InboxPrefix = TopicRoot + "graph.inbox.";
    public const string StatePrefix = TopicRoot + "graph.public.";
    public const string EventRouterClientId = "core-event-router";

    /// <summary>The principal of the rights every client that logs in to the broker has.</summary>
    public const string Everyone = "User:*";

    /// <summary>The name of the cluster resource in an ACL.</summary>
    public const string ClusterName = "kafka-cluster";

    /// <summary>
    /// The ACL resource type of transactional ids. Confluent.Kafka's enum lacks it; librdkafka and the
    /// Kafka protocol use 5.
    /// </summary>
    public const ResourceType TransactionalId = (ResourceType)5;

    /// <summary>
    /// The slugs no module may have, as in the PluginHost and the AppRegistry: the event router's namespace takes
    /// <c>graph</c>, the PluginHost's debug API <c>debug</c>. A module with such a slug gets no Keycloak client, Kafka
    /// rights or inbox.
    /// </summary>
    public static readonly IReadOnlySet<string> ReservedSlugs = new HashSet<string>(["graph", "debug"], StringComparer.Ordinal);

    [GeneratedRegex("^(?:core|app)-([a-z][a-z0-9]*(?:-[a-z0-9]+)*)$")]
    private static partial Regex ModulePattern();

    private static readonly AclOperation[] OwnerOperations =
    [
        AclOperation.Create, AclOperation.Write, AclOperation.Describe,
        AclOperation.DescribeConfigs, AclOperation.AlterConfigs,
    ];

    private static readonly AclOperation[] ConfigOperations =
    [
        AclOperation.Describe, AclOperation.DescribeConfigs, AclOperation.AlterConfigs,
    ];

    private static readonly AclOperation[] ReadOperations =
    [
        AclOperation.Read, AclOperation.Describe, AclOperation.DescribeConfigs,
    ];

    /// <summary>
    /// Whether the client id can be a module and get rights: it matches
    /// <c>^(core|app)-[a-z][a-z0-9]*(-[a-z0-9]+)*$</c> and its slug, the id without <c>core-</c> or <c>app-</c>, is none
    /// of the <see cref="ReservedSlugs"/>.
    /// </summary>
    public static bool IsModuleId(string clientId) =>
        PatternSlug(clientId) is { } slug && !ReservedSlugs.Contains(slug);

    /// <summary>Whether the client id has the form of a module but one of the <see cref="ReservedSlugs"/>.</summary>
    public static bool HasReservedSlug(string clientId) =>
        PatternSlug(clientId) is { } slug && ReservedSlugs.Contains(slug);

    private static string? PatternSlug(string clientId) =>
        ModulePattern().Match(clientId) is { Success: true } match ? match.Groups[1].Value : null;

    /// <summary>The name of the module's inbox topic, or null when the client can have none.</summary>
    public static string? InboxTopic(string clientId) =>
        clientId != EventRouterClientId && IsModuleId(clientId) ? InboxPrefix + clientId : null;

    /// <summary>The prefix of the topics the module owns: <c>ekkodale.gaeco.&lt;client id&gt;.</c>.</summary>
    public static string OwnTopicPrefix(string clientId) => TopicRoot + clientId + ".";

    /// <summary>The inbox topic of the app, or null when it has none.</summary>
    public static string? InboxTopic(KafkaApp app) => app.Inbox ? InboxTopic(app.ClientId) : null;

    /// <summary>The rights of one module.</summary>
    public static IReadOnlyList<AclBinding> ForApp(KafkaApp app)
    {
        var clientId = app.ClientId;
        if (!IsModuleId(clientId))
            return [];

        var principal = "User:" + clientId;
        var router = clientId == EventRouterClientId;

        var bindings = new List<AclBinding>();
        if (InboxTopic(app) is { } inbox)
        {
            bindings.Add(Allow(principal, ResourceType.Topic, inbox, ResourcePatternType.Literal, AclOperation.Write));
            bindings.Add(Allow(principal, ResourceType.Topic, inbox, ResourcePatternType.Literal, AclOperation.Read));
        }
        bindings.AddRange(TopicPrefix(principal, OwnTopicPrefix(clientId), OwnerOperations));
        if (router)
        {
            bindings.AddRange(TopicPrefix(principal, StatePrefix, OwnerOperations));
            bindings.Add(Allow(principal, ResourceType.Topic, StatePrefix, ResourcePatternType.Prefixed, AclOperation.Read));
            bindings.AddRange(TopicPrefix(principal, InboxPrefix, ConfigOperations));
            bindings.Add(Allow(principal, ResourceType.Topic, InboxPrefix, ResourcePatternType.Prefixed, AclOperation.Read));
        }
        bindings.Add(Allow(principal, TransactionalId, clientId + ".", ResourcePatternType.Prefixed, AclOperation.Write));
        bindings.Add(Allow(principal, TransactionalId, clientId + ".", ResourcePatternType.Prefixed, AclOperation.Describe));
        bindings.Add(Allow(principal, ResourceType.Group, clientId + ".", ResourcePatternType.Prefixed, AclOperation.Read));
        bindings.Add(Allow(principal, ResourceType.Group, clientId + ".", ResourcePatternType.Prefixed, AclOperation.Describe));
        if (!router)
        {
            foreach (var prefix in StatePrefixes(app.UseCases))
                bindings.AddRange(TopicPrefix(principal, prefix, ReadOperations));
        }
        else
        {
            bindings.Add(Allow(principal, ResourceType.Group, "*", ResourcePatternType.Literal, AclOperation.Describe));
            // DescribeAcls: the router asks which apps may read a use case's state topic.
            bindings.Add(Allow(principal, ResourceType.Broker, ClusterName, ResourcePatternType.Literal, AclOperation.Describe));
        }
        return bindings;
    }

    /// <summary>
    /// The prefixes of the state topics a grant reads: <c>ekkodale.gaeco.graph.public.</c> for all use cases,
    /// else <c>ekkodale.gaeco.graph.public.&lt;useCaseId&gt;.</c> per use case.
    /// </summary>
    public static IEnumerable<string> StatePrefixes(UseCaseGrant grant) =>
        grant.All ? [StatePrefix] : grant.UseCaseIds.Distinct().Select(id => $"{StatePrefix}{id}.");

    /// <summary>
    /// The rights of everyone (<c>User:*</c>): read on the topics <c>ekkodale.gaeco.&lt;client id&gt;.*</c> of each of
    /// <paramref name="apps"/>, so a topic any of them creates is readable at once.
    /// </summary>
    public static IReadOnlyList<AclBinding> ForEveryone(IEnumerable<KafkaApp> apps) =>
        apps.Select(app => app.ClientId).Where(IsModuleId)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .SelectMany(clientId => TopicPrefix(Everyone, OwnTopicPrefix(clientId), ReadOperations))
            .ToList();

    /// <summary>The rights of all <paramref name="apps"/> together, with those of everyone.</summary>
    public static IReadOnlyList<AclBinding> ForApps(IEnumerable<KafkaApp> apps)
    {
        var distinct = apps.DistinctBy(app => app.ClientId, StringComparer.Ordinal).ToList();
        return [.. distinct.SelectMany(ForApp), .. ForEveryone(distinct)];
    }

    /// <summary>The bindings in <paramref name="existing"/> that <paramref name="desired"/> does not have.</summary>
    public static IReadOnlyList<AclBinding> Surplus(IEnumerable<AclBinding> existing, IReadOnlyList<AclBinding> desired)
    {
        var wanted = desired.Select(Identity).ToHashSet();
        return existing.Where(binding => !wanted.Contains(Identity(binding))).ToList();
    }

    /// <summary>The bindings in <paramref name="desired"/> that <paramref name="existing"/> does not have.</summary>
    public static IReadOnlyList<AclBinding> Missing(IEnumerable<AclBinding> existing, IReadOnlyList<AclBinding> desired)
    {
        var present = existing.Select(Identity).ToHashSet();
        return desired.Where(binding => !present.Contains(Identity(binding))).ToList();
    }

    private static (ResourceType, string, ResourcePatternType, string, string, AclOperation, AclPermissionType) Identity(AclBinding b) =>
        (b.Pattern.Type, b.Pattern.Name, b.Pattern.ResourcePatternType, b.Entry.Principal, b.Entry.Host, b.Entry.Operation, b.Entry.PermissionType);

    private static IEnumerable<AclBinding> TopicPrefix(string principal, string prefix, AclOperation[] operations) =>
        operations.Select(operation => Allow(principal, ResourceType.Topic, prefix, ResourcePatternType.Prefixed, operation));

    private static AclBinding Allow(
        string principal, ResourceType type, string name, ResourcePatternType patternType, AclOperation operation) => new()
    {
        Pattern = new ResourcePattern { Type = type, Name = name, ResourcePatternType = patternType },
        Entry = new AccessControlEntry
        {
            Principal = principal,
            Host = "*",
            Operation = operation,
            PermissionType = AclPermissionType.Allow,
        },
    };
}

/// <summary>A module client with Kafka access.</summary>
/// <param name="ClientId">The Keycloak client id, the broker's principal.</param>
/// <param name="Inbox">Whether it has an inbox to the event router.</param>
public sealed record KafkaApp(string ClientId, bool Inbox)
{
    /// <summary>The use cases whose state topics it reads; none by default.</summary>
    public UseCaseGrant UseCases { get; init; } = UseCaseGrant.None;
}

/// <summary>The use cases an app may read and write: all of them, or those listed.</summary>
/// <param name="All">Every use case, also those created later.</param>
/// <param name="UseCaseIds">The use cases, when not <paramref name="All"/>.</param>
public sealed record UseCaseGrant(bool All, IReadOnlyList<Guid> UseCaseIds)
{
    /// <summary>No use case.</summary>
    public static readonly UseCaseGrant None = new(false, []);

    /// <summary>Every use case.</summary>
    public static readonly UseCaseGrant Everything = new(true, []);

    /// <summary>The listed use cases, without duplicates, in order.</summary>
    public static UseCaseGrant Of(IEnumerable<Guid> useCaseIds) => new(false, [.. useCaseIds.Distinct().Order()]);

    /// <summary>Equal when both are all, or list the same use cases in the same order.</summary>
    public bool Equals(UseCaseGrant? other) =>
        other is not null && All == other.All && (All || UseCaseIds.SequenceEqual(other.UseCaseIds));

    public override int GetHashCode() =>
        All ? 1 : UseCaseIds.Aggregate(17, (hash, id) => HashCode.Combine(hash, id));
}
