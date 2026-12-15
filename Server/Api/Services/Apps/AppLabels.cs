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
using Gaeco.PlatformConfig.Api.Services.Kafka;
using Gaeco.PlatformConfig.Domain.Models;

namespace Gaeco.PlatformConfig.Api.Services.Apps;

/// <summary>
/// Reads the <c>app.*</c> labels of services into the Keycloak clients they declare.
/// <list type="bullet">
/// <item><c>app.client: &lt;client id&gt;</c>: the service belongs to the Keycloak client of that id, of the form
/// <c>core-&lt;slug&gt;</c> or <c>app-&lt;slug&gt;</c> (<see cref="KafkaAppAcls.IsModuleId"/>): the repo name, e.g.
/// <c>core-use-case</c>, for the module's own client, or <c>&lt;repo name&gt;-&lt;part&gt;</c> for a side client, which
/// gets no module rights in Kafka. The id is required; several services may share it.</item>
/// <item>With <c>app.mfe.*</c> the service is an MFE, otherwise a backend.</item>
/// <item><c>app.client.kafka</c>, <c>app.client.inbox</c> (<c>true</c>/<c>false</c>) and
/// <c>app.client.role.&lt;name&gt;</c> (value: its description) belong to the client: the union over its services counts.</item>
/// <item><c>app.client.audiences</c>: the client ids of the other module servers the client's plugin calls,
/// comma-separated; its exchanged token names them in <c>aud</c>. Needs an MFE of the client.</item>
/// <item><c>app.client.secret</c>: the secret of the client, on each of its backend services with the same value; the
/// package generates it. An MFE needs none. Returned apart from the clients and never stored.</item>
/// </list>
/// Every client with an MFE gets the platform role <c>user</c> ("may open the plugin"); an app cannot declare it.
/// Other <c>app.*</c> labels are not the registration's and are ignored.
/// </summary>
public static partial class AppLabels
{
    public const string Client = "app.client";
    public const string Kafka = "app.client.kafka";
    public const string Inbox = "app.client.inbox";
    public const string RolePrefix = "app.client.role.";
    public const string Audiences = "app.client.audiences";
    public const string Secret = "app.client.secret";
    public const string MfePrefix = "app.mfe.";
    public const string MfeId = "app.mfe.id";

    /// <summary>The client role every client with an MFE gets: whoever holds it may open the plugin.</summary>
    public const string UserRole = "user";

    /// <summary>The description of <see cref="UserRole"/>.</summary>
    public const string UserRoleDescription = "Darf das Plugin öffnen";

    private const string ClientPrefix = "app.client.";

    [GeneratedRegex("^[a-z0-9-]+$")]
    private static partial Regex NamePattern();

    /// <summary>True for a package id or role name: lowercase letters, digits and <c>-</c>.</summary>
    public static bool IsValidName(string name) => NamePattern().IsMatch(name);

    /// <summary>
    /// The errors in a value of <c>app.client</c>, empty when it has the form of a module id
    /// (<see cref="KafkaAppAcls.IsModuleId"/>): <c>core-</c> or <c>app-</c>, then lowercase letters and digits in parts joined
    /// by single <c>-</c>, and no reserved slug. Side clients have the same form.
    /// </summary>
    public static List<string> ClientIdErrors(string? clientId)
    {
        if (string.IsNullOrEmpty(clientId))
            return [$"{Client} needs the client id, the repo name, e.g. {Client}: core-use-case."];
        if (KafkaAppAcls.HasReservedSlug(clientId))
            return [$"the client id {clientId} is reserved."];
        if (!KafkaAppAcls.IsModuleId(clientId))
            return [$"the client id '{clientId}' in {Client} must be core-<slug> or app-<slug>, the slug lowercase letters and digits in parts joined by single '-', starting with a letter."];
        return [];
    }

    /// <inheritdoc cref="Parse(IReadOnlyDictionary{string, Dictionary{string, string?}}, out Dictionary{string, string}, bool)"/>
    public static List<AppClient> Parse(IReadOnlyDictionary<string, Dictionary<string, string?>> services) =>
        Parse(services, out _);

    /// <summary>The clients the labels declare, ordered by client id.</summary>
    /// <param name="services">The <c>app.*</c> labels of each service.</param>
    /// <param name="secrets">Per client id the value of <c>app.client.secret</c>, where its backends name one.</param>
    /// <param name="secretsRequired">True: every client with a backend needs <c>app.client.secret</c>.</param>
    /// <exception cref="AppRegistrationException">400 with every error found; none names a secret's value.</exception>
    public static List<AppClient> Parse(
        IReadOnlyDictionary<string, Dictionary<string, string?>> services,
        out Dictionary<string, string> secrets,
        bool secretsRequired = false)
    {
        var errors = new List<string>();
        var clients = new SortedDictionary<string, AppClient>(StringComparer.Ordinal);
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        secrets = found;
        foreach (var (service, labels) in services.OrderBy(s => s.Key, StringComparer.Ordinal))
            ParseService(service, labels, clients, found, errors);

        if (secretsRequired)
        {
            foreach (var client in clients.Values.Where(c => c.HasBackend && !found.ContainsKey(c.ClientId)))
                errors.Add($"Client {client.ClientId}: its backend services ({string.Join(", ", client.BackendServices)}) need " +
                    $"{Secret}, the client's secret, e.g. {Secret}=${{KEYCLOAK_CLIENT_SECRET}} from a generated field of the package.");
        }

        foreach (var client in clients.Values.Where(c => c.Inbox && !c.Kafka))
            errors.Add($"Client {client.ClientId}: {Inbox} needs {Kafka}.");
        foreach (var client in clients.Values.Where(c => c.Audiences.Count > 0 && !c.Mfe))
            errors.Add($"Client {client.ClientId}: {Audiences} needs an MFE of the client; it names the servers its plugin calls.");
        foreach (var client in clients.Values.Where(c => c.Mfe))
            client.Roles = WithRole(client.Roles, UserRole, UserRoleDescription);

        if (errors.Count > 0)
            throw new AppRegistrationException(StatusCodes.Status400BadRequest, errors);
        return [.. clients.Values];
    }

    private static void ParseService(
        string service, Dictionary<string, string?> labels, SortedDictionary<string, AppClient> clients,
        Dictionary<string, string> secrets, List<string> errors)
    {
        var isMfe = labels.Keys.Any(key => key.StartsWith(MfePrefix, StringComparison.Ordinal));
        if (labels.ContainsKey(MfeId))
            errors.Add($"Service '{service}': {MfeId} is no longer used; the plugin id is the client id from {Client}.");

        if (!labels.TryGetValue(Client, out var name))
        {
            if (isMfe)
                errors.Add($"Service '{service}': an MFE needs {Client}.");
            foreach (var key in labels.Keys.Where(key => key.StartsWith(ClientPrefix, StringComparison.Ordinal)))
                errors.Add($"Service '{service}': {key} needs {Client} on the same service.");
            return;
        }

        if (ClientIdErrors(name) is [_, ..] idErrors)
        {
            errors.AddRange(idErrors.Select(error => $"Service '{service}': {error}"));
            return;
        }

        var clientId = name!;
        if (!clients.TryGetValue(clientId, out var client))
            clients[clientId] = client = new AppClient { ClientId = clientId };

        if (isMfe)
            client.Mfe = true;
        else
            client.BackendServices.Add(service);

        foreach (var (key, value) in labels.Where(l => l.Key.StartsWith(ClientPrefix, StringComparison.Ordinal)))
        {
            if (key == Kafka)
                client.Kafka |= ParseFlag(service, key, value, errors);
            else if (key == Inbox)
                client.Inbox |= ParseFlag(service, key, value, errors);
            else if (key == Audiences)
                AddAudiences(service, client, value, errors);
            else if (key == Secret)
                AddSecret(service, client, isMfe, value, secrets, errors);
            else if (key.StartsWith(RolePrefix, StringComparison.Ordinal))
                AddRole(service, client, key[RolePrefix.Length..], value ?? string.Empty, errors);
            else
                errors.Add($"Service '{service}': unknown label {key}.");
        }
    }

    private static bool ParseFlag(string service, string key, string? value, List<string> errors)
    {
        if (string.Equals(value, "true", StringComparison.OrdinalIgnoreCase))
            return true;
        if (!string.Equals(value, "false", StringComparison.OrdinalIgnoreCase))
            errors.Add($"Service '{service}': {key} must be 'true' or 'false', not '{value}'.");
        return false;
    }

    /// <summary>
    /// Adds the client ids in <c>app.client.audiences</c>: comma-separated, each a valid value of <c>app.client</c> other
    /// than the client's own, whose server is in the audience anyway.
    /// </summary>
    private static void AddAudiences(string service, AppClient client, string? value, List<string> errors)
    {
        var ids = (value ?? string.Empty).Split(',', StringSplitOptions.TrimEntries);
        if (ids.Any(string.IsNullOrEmpty))
        {
            errors.Add($"Service '{service}': {Audiences} needs client ids separated by ',', e.g. {Audiences}: core-access,core-ontology.");
            return;
        }

        var audiences = new List<string>();
        foreach (var id in ids)
        {
            if (ClientIdErrors(id).Count > 0)
                errors.Add($"Service '{service}': {Audiences} names '{id}', which is no valid client id in {Client}.");
            else if (id == client.ClientId)
                errors.Add($"Service '{service}': {Audiences} names the client's own server '{id}', which is always in the audience.");
            else
                audiences.Add(id);
        }
        client.Audiences = [.. client.Audiences.Union(audiences).Order(StringComparer.Ordinal)];
    }

    /// <summary>The secret of a backend service; all backends of a client name the same one.</summary>
    private static void AddSecret(
        string service, AppClient client, bool isMfe, string? value, Dictionary<string, string> secrets, List<string> errors)
    {
        if (isMfe)
            errors.Add($"Service '{service}': {Secret} belongs on the backend services of the client; an MFE needs no secret.");
        else if (string.IsNullOrEmpty(value))
            errors.Add($"Service '{service}': {Secret} needs the client's secret.");
        else if (secrets.TryGetValue(client.ClientId, out var other) && other != value)
            errors.Add($"Client {client.ClientId}: its backend services name different values in {Secret}.");
        else
            secrets[client.ClientId] = value;
    }

    private static void AddRole(string service, AppClient client, string role, string description, List<string> errors)
    {
        if (!IsValidName(role))
        {
            errors.Add($"Service '{service}': the role '{role}' may contain only lowercase letters, digits and '-'.");
            return;
        }
        if (role == UserRole)
        {
            errors.Add($"Service '{service}': the role {UserRole} is the platform's; every client with an MFE gets it.");
            return;
        }
        if (client.Roles.TryGetValue(role, out var other) && other != description)
        {
            errors.Add($"Client {client.ClientId}: the role {role} has two different descriptions.");
            return;
        }
        client.Roles = WithRole(client.Roles, role, description);
    }

    private static Dictionary<string, string> WithRole(Dictionary<string, string> roles, string role, string description) =>
        roles.Append(new KeyValuePair<string, string>(role, description))
            .DistinctBy(r => r.Key)
            .OrderBy(r => r.Key, StringComparer.Ordinal)
            .ToDictionary();
}
