// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Microsoft.Extensions.Options;
using Gaeco.PlatformConfig.Api.Core.Options;
using Gaeco.PlatformConfig.Api.Shared.DTOs;
using Gaeco.PlatformConfig.Api.Services.Interfaces.Keycloak;
using Gaeco.PlatformConfig.Api.Services.Kafka;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Gaeco.PlatformConfig.Api.Services.Keycloak;

/// <summary>
/// Implementation of the IKeycloakClientManager interface.
/// Provides functionality to manage Keycloak clients, roles and tokens.
/// </summary>
public class KeycloakClientManager : IKeycloakClientManager
{
    private readonly HttpClient _http;
    private readonly KeycloakOptions _options;
    private readonly ILogger<KeycloakClientManager> _logger;
    private readonly IKeycloakHelper _keycloakHelper;
    private const string JsonMediaType = "application/json";

    /// <summary>
    /// Initializes a new instance of the KeycloakClientManager class.
    /// </summary>
    /// <param name="options">Keycloak OpenID configuration options</param>
    /// <param name="httpClientFactory">Factory for creating HTTP clients</param>
    /// <param name="logger">Logger instance</param>
    /// <param name="keycloakHelper">Helper for Keycloak operations</param>
    public KeycloakClientManager(
        IOptions<KeycloakOptions> options,
        IHttpClientFactory httpClientFactory,
        ILogger<KeycloakClientManager> logger,
        IKeycloakHelper keycloakHelper)
    {
        _http = httpClientFactory.CreateClient("KeycloakClient");
        _options = options.Value;
        _logger = logger;
        _keycloakHelper = keycloakHelper;
    }

    /// <inheritdoc />
    public async Task<string?> CreateClientWithTokenExchange(string clientName)
    {
        await _keycloakHelper.AuthenticateClient(_http);

        // Check if client exists or create a new one
        string? clientId = await GetClientIdByName(clientName);
        if (string.IsNullOrEmpty(clientId))
        {
            clientId = await CreateClient(clientName);
            if (string.IsNullOrEmpty(clientId))
            {
                return null;
            }
        }

        // Configure client for token exchange
        await CreateClientRoles(clientId, ["admin", "user"]);
        // admin is a composite role and therefore inherits everything user is allowed to do
        await AddCompositeClientRoles(clientId, "admin", ["user"]);
        await AddClientRolesToAdminGroup(clientId, ["admin"]);
        await LimitTokenRoles(clientId);

        return clientId;
    }

    /// <summary>The audience mappers among <paramref name="mappers"/>, with their id and the client they add.</summary>
    private static IEnumerable<(string? Id, string ClientId)> AudienceMappers(JsonArray? mappers) =>
        (mappers ?? [])
            .Where(mapper => mapper?["protocolMapper"]?.GetValue<string>() == AudienceMapper)
            .Select(mapper => (mapper!["id"]?.GetValue<string>(), mapper["config"]?[IncludedClientAudience]?.GetValue<string>()))
            .Where(mapper => !string.IsNullOrEmpty(mapper.Item2))
            .Select(mapper => (mapper.Item1, mapper.Item2!));

    private const string AudienceMapper = "oidc-audience-mapper";
    private const string IncludedClientAudience = "included.client.audience";

    /// <inheritdoc />
    public async Task<string?> CreateClient(string clientName)
    {
        var clientData = new
        {
            clientId = clientName,
            name = $"gaeco-app: {clientName}",
            description = $"Client for {clientName} app",
            enabled = true,
            protocol = "openid-connect",
            standardFlowEnabled = false,
            directAccessGrantsEnabled = true,
            implicitFlowEnabled = true,
            publicClient = false,
            // The backend logs in with client credentials, e.g. to Kafka.
            serviceAccountsEnabled = true,
            // Its tokens carry its own roles and its scope mappings only (LimitTokenRoles).
            fullScopeAllowed = false
        };

        await _http.PostAsync(
            $"{_options.Host}/admin/realms/{_options.Realm}/clients",
            new StringContent(JsonSerializer.Serialize(clientData), Encoding.UTF8, JsonMediaType));

        return await GetClientIdByName(clientName);
    }

    /// <inheritdoc />
    public async Task<string?> GetClientIdByName(string clientName)
    {
        var response = await _http.GetAsync(
            $"{_options.Host}/admin/realms/{_options.Realm}/clients?clientId={clientName}");

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogError("Failed to get client: {ErrorContent}",
                await response.Content.ReadAsStringAsync());
            return null;
        }

        var clients = await JsonSerializer.DeserializeAsync<JsonElement[]>(
            await response.Content.ReadAsStreamAsync());

        return clients is { Length: > 0 }
            ? clients[0].GetProperty("id").GetString()
            : null;
    }

    /// <inheritdoc />
    public async Task CreateClientRoles(string clientId, string[] roleNames)
    {
        foreach (var roleName in roleNames)
        {
            if (await CheckIfClientRoleExists(clientId, roleName))
            {
                _logger.LogInformation("Client role {RoleName} already exists for client {ClientId}",
                    roleName, clientId);
                continue;
            }

            var roleData = new { name = roleName, description = $"Role {roleName} for client" };

            await _http.PostAsync(
                $"{_options.Host}/admin/realms/{_options.Realm}/clients/{clientId}/roles",
                new StringContent(JsonSerializer.Serialize(roleData), Encoding.UTF8, JsonMediaType));
        }
    }

    /// <inheritdoc />
    public async Task<bool> CheckIfClientRoleExists(string clientId, string roleName)
    {
        var response = await _http.GetAsync(
            $"{_options.Host}/admin/realms/{_options.Realm}/clients/{clientId}/roles/{roleName}");

        return response.IsSuccessStatusCode;
    }

    /// <inheritdoc />
    public async Task<bool> EnableKafkaLogin(string clientName)
    {
        await _keycloakHelper.AuthenticateClient(_http);

        var clientId = await GetClientIdByName(clientName);
        if (string.IsNullOrEmpty(clientId))
            return false;

        var clientUrl = $"{_options.Host}/admin/realms/{_options.Realm}/clients/{clientId}";
        var client = JsonNode.Parse(await GetStringOrThrow(clientUrl))!.AsObject();
        if (client["serviceAccountsEnabled"]?.GetValue<bool>() != true)
        {
            client["serviceAccountsEnabled"] = true;
            await EnsureSuccess(await _http.PutAsync(clientUrl, Json(client)), $"enable the service account of {clientName}");
        }

        var scopeId = await GetOrCreateKafkaScope();
        await EnsureSuccess(
            await _http.PutAsync($"{clientUrl}/optional-client-scopes/{scopeId}", null),
            $"assign the scope {KafkaLogin.Scope} to {clientName}");
        return true;
    }

    /// <summary>
    /// The client scope "kafka": its audience mapper adds the audience the broker requires.
    /// </summary>
    private async Task<string> GetOrCreateKafkaScope()
    {
        var scopesUrl = $"{_options.Host}/admin/realms/{_options.Realm}/client-scopes";
        var existing = FindScope(await GetStringOrThrow(scopesUrl), KafkaLogin.Scope);
        if (existing is not null)
            return existing;

        var scope = new
        {
            name = KafkaLogin.Scope,
            description = "Login to the gaeco Kafka broker",
            protocol = "openid-connect",
            attributes = new Dictionary<string, string>
            {
                ["include.in.token.scope"] = "true",
                ["display.on.consent.screen"] = "false",
            },
            protocolMappers = new[]
            {
                new
                {
                    name = "kafka-audience",
                    protocol = "openid-connect",
                    protocolMapper = "oidc-audience-mapper",
                    config = new Dictionary<string, string>
                    {
                        ["included.custom.audience"] = KafkaLogin.Audience,
                        ["access.token.claim"] = "true",
                        ["id.token.claim"] = "false",
                        ["introspection.token.claim"] = "true",
                    },
                },
            },
        };
        var response = await _http.PostAsync(scopesUrl, Json(scope));
        // Conflict: created in the meantime.
        if (response.StatusCode != HttpStatusCode.Conflict)
            await EnsureSuccess(response, $"create the client scope {KafkaLogin.Scope}");

        return FindScope(await GetStringOrThrow(scopesUrl), KafkaLogin.Scope)
            ?? throw new KeycloakException($"Client scope {KafkaLogin.Scope} not found after creating it");
    }

    private static string? FindScope(string scopesJson, string name) =>
        JsonNode.Parse(scopesJson)!.AsArray()
            .FirstOrDefault(scope => scope?["name"]?.GetValue<string>() == name)?["id"]?.GetValue<string>();

    private async Task<string> GetStringOrThrow(string url)
    {
        var response = await _http.GetAsync(url);
        await EnsureSuccess(response, $"read {url}");
        return await response.Content.ReadAsStringAsync();
    }

    private static async Task EnsureSuccess(HttpResponseMessage response, string action)
    {
        if (!response.IsSuccessStatusCode)
            throw new KeycloakException(
                $"Failed to {action}: {response.StatusCode} - {await response.Content.ReadAsStringAsync()}");
    }

    private static StringContent Json(object value) =>
        new(JsonSerializer.Serialize(value), Encoding.UTF8, JsonMediaType);

    /// <inheritdoc />
    public async Task<bool> DeleteClient(string clientName)
    {
        await _keycloakHelper.AuthenticateClient(_http);

        var clientId = await GetClientIdByName(clientName);
        if (string.IsNullOrWhiteSpace(clientId))
        {
            return false;
        }

        var response = await _http.DeleteAsync(
            $"{_options.Host}/admin/realms/{_options.Realm}/clients/{clientId}");

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning("Failed to delete Keycloak client {ClientName}: {StatusCode}",
                clientName, response.StatusCode);
            return false;
        }

        return true;
    }

    private string AdminUrl => $"{_options.Host}/admin/realms/{_options.Realm}";

    /// <inheritdoc />
    public async Task<KeycloakAppClient?> FindAppClient(string clientId)
    {
        await _keycloakHelper.AuthenticateClient(_http);

        var client = JsonNode.Parse(await GetStringOrThrow($"{AdminUrl}/clients?clientId={Uri.EscapeDataString(clientId)}"))!
            .AsArray()
            .FirstOrDefault(c => c?["clientId"]?.GetValue<string>() == clientId);
        if (client is null)
            return null;

        var id = client["id"]!.GetValue<string>();
        var scopes = JsonNode.Parse(await GetStringOrThrow($"{AdminUrl}/clients/{id}/optional-client-scopes"))!.AsArray();
        return new KeycloakAppClient(
            id,
            client["enabled"]?.GetValue<bool>() == true,
            client["serviceAccountsEnabled"]?.GetValue<bool>() == true,
            scopes.Any(scope => scope?["name"]?.GetValue<string>() == KafkaLogin.Scope));
    }

    /// <inheritdoc />
    public async Task<string> CreateAppClient(string clientId, bool serviceAccount, string? secret = null)
    {
        var client = new JsonObject
        {
            ["clientId"] = clientId,
            ["name"] = $"gaeco-app: {clientId}",
            ["enabled"] = true,
            ["protocol"] = "openid-connect",
            ["publicClient"] = false,
            ["standardFlowEnabled"] = false,
            ["implicitFlowEnabled"] = false,
            ["directAccessGrantsEnabled"] = false,
            ["serviceAccountsEnabled"] = serviceAccount,
            // Its tokens carry its own roles and its scope mappings only (LimitTokenRoles).
            ["fullScopeAllowed"] = false,
            ["attributes"] = new JsonObject { [KeycloakAppClient.AppAttribute] = "true" },
        };
        if (secret is not null)
            client["secret"] = secret;
        var response = await _http.PostAsync($"{AdminUrl}/clients", Json(client));
        // Conflict: created in the meantime.
        if (response.StatusCode != HttpStatusCode.Conflict)
            await EnsureSuccess(response, $"create the client {clientId}");

        return await GetClientIdByName(clientId)
            ?? throw new KeycloakException($"Client {clientId} not found after creating it");
    }

    /// <inheritdoc />
    public async Task UpdateAppClient(string id, bool enabled, bool serviceAccount)
    {
        var url = $"{AdminUrl}/clients/{id}";
        var client = JsonNode.Parse(await GetStringOrThrow(url))!.AsObject();
        if (client["attributes"] is not JsonObject attributes)
            client["attributes"] = attributes = [];

        var changed = false;
        if (client["enabled"]?.GetValue<bool>() != enabled)
        {
            client["enabled"] = enabled;
            changed = true;
        }
        if (client["serviceAccountsEnabled"]?.GetValue<bool>() != serviceAccount)
        {
            client["serviceAccountsEnabled"] = serviceAccount;
            changed = true;
        }
        if (attributes[KeycloakAppClient.AppAttribute]?.GetValue<string>() != "true")
        {
            attributes[KeycloakAppClient.AppAttribute] = "true";
            changed = true;
        }
        if (!changed)
            return;

        // Without the secret the update leaves it as it is.
        client.Remove("secret");
        await EnsureSuccess(await _http.PutAsync(url, Json(client)), $"update the client {client["clientId"]}");
    }

    /// <inheritdoc />
    public async Task DeleteAppClient(string id)
    {
        var response = await _http.DeleteAsync($"{AdminUrl}/clients/{id}");
        if (response.StatusCode != HttpStatusCode.NotFound)
            await EnsureSuccess(response, $"delete the client {id}");
    }

    /// <inheritdoc />
    public async Task AddKafkaScope(string id)
    {
        var scopeId = await GetOrCreateKafkaScope();
        await EnsureSuccess(
            await _http.PutAsync($"{AdminUrl}/clients/{id}/optional-client-scopes/{scopeId}", null),
            $"assign the scope {KafkaLogin.Scope} to the client {id}");
    }

    /// <inheritdoc />
    public async Task RemoveKafkaScope(string id)
    {
        var scopeId = FindScope(await GetStringOrThrow($"{AdminUrl}/client-scopes"), KafkaLogin.Scope);
        if (scopeId is null)
            return;
        var response = await _http.DeleteAsync($"{AdminUrl}/clients/{id}/optional-client-scopes/{scopeId}");
        if (response.StatusCode != HttpStatusCode.NotFound)
            await EnsureSuccess(response, $"remove the scope {KafkaLogin.Scope} from the client {id}");
    }

    /// <inheritdoc />
    public async Task<Dictionary<string, string>> GetAppClientRoles(string id) =>
        JsonNode.Parse(await GetStringOrThrow($"{AdminUrl}/clients/{id}/roles"))!
            .AsArray()
            .ToDictionary(
                role => role!["name"]!.GetValue<string>(),
                role => role!["description"]?.GetValue<string>() ?? string.Empty);

    /// <inheritdoc />
    public async Task CreateAppClientRole(string id, string role, string description)
    {
        var response = await _http.PostAsync($"{AdminUrl}/clients/{id}/roles", Json(new { name = role, description }));
        // Conflict: created in the meantime.
        if (response.StatusCode != HttpStatusCode.Conflict)
            await EnsureSuccess(response, $"create the role {role}");
    }

    /// <inheritdoc />
    public async Task UpdateAppClientRole(string id, string role, string description) =>
        await EnsureSuccess(
            await _http.PutAsync($"{AdminUrl}/clients/{id}/roles/{Uri.EscapeDataString(role)}", Json(new { name = role, description })),
            $"update the role {role}");

    /// <inheritdoc />
    public async Task DeleteAppClientRole(string id, string role)
    {
        var response = await _http.DeleteAsync($"{AdminUrl}/clients/{id}/roles/{Uri.EscapeDataString(role)}");
        if (response.StatusCode != HttpStatusCode.NotFound)
            await EnsureSuccess(response, $"delete the role {role}");
    }

    /// <inheritdoc />
    public async Task AssignAppClientRolesToAdminGroup(string id, IReadOnlyCollection<string> roles) =>
        await AddClientRolesToAdminGroup(id, [.. roles]);

    /// <inheritdoc />
    public async Task AssignRealmManagementRoles(string id, IReadOnlyCollection<string> roles)
    {
        if (roles.Count == 0)
            return;

        var userId = JsonNode.Parse(await GetStringOrThrow($"{AdminUrl}/clients/{id}/service-account-user"))!["id"]!
            .GetValue<string>();
        var realmManagement = await GetClientIdByName(RealmManagementClient)
            ?? throw new KeycloakException($"Client {RealmManagementClient} not found");
        var rolesUrl = $"{AdminUrl}/clients/{realmManagement}/roles";

        await AddMissingRoles($"{AdminUrl}/users/{userId}/role-mappings/clients/{realmManagement}", roles, rolesUrl,
            $"assign roles of {RealmManagementClient} to the service account of the client {id}");
        // Without full scope the token carries a role only with a scope mapping.
        await AddMissingRoles($"{AdminUrl}/clients/{id}/scope-mappings/clients/{realmManagement}", roles, rolesUrl,
            $"map roles of {RealmManagementClient} into the scope of the client {id}");
        await AddAdminApiScope(id);
    }

    /// <summary>The client scope whose audience the Keycloak Admin API requires from Keycloak 26.8.2 on.</summary>
    internal const string AdminApiScope = "kc-admin-api";

    /// <summary>
    /// Makes <see cref="AdminApiScope"/> a default scope of the client. A Keycloak without the scope needs none.
    /// </summary>
    private async Task AddAdminApiScope(string id)
    {
        var scopeId = FindScope(await GetStringOrThrow($"{AdminUrl}/client-scopes"), AdminApiScope);
        if (scopeId is null
            || FindScope(await GetStringOrThrow($"{AdminUrl}/clients/{id}/default-client-scopes"), AdminApiScope) is not null)
            return;

        await EnsureSuccess(
            await _http.PutAsync($"{AdminUrl}/clients/{id}/default-client-scopes/{scopeId}", null),
            $"add the client scope {AdminApiScope} to the client {id}");
    }

    private const string RealmManagementClient = "realm-management";

    /// <summary>
    /// Posts the roles a list of role mappings lacks. <paramref name="rolesUrl"/> lists the roles of their client,
    /// each by name below it.
    /// </summary>
    private async Task AddMissingRoles(string mappingsUrl, IEnumerable<string> roles, string rolesUrl, string action)
    {
        var held = JsonNode.Parse(await GetStringOrThrow(mappingsUrl))!.AsArray()
            .Select(role => role?["name"]?.GetValue<string>())
            .ToHashSet();
        var missing = new JsonArray();
        foreach (var role in roles.Where(role => !held.Contains(role)))
            missing.Add(JsonNode.Parse(await GetStringOrThrow($"{rolesUrl}/{Uri.EscapeDataString(role)}")));
        if (missing.Count == 0)
            return;

        await EnsureSuccess(
            await _http.PostAsync(mappingsUrl, new StringContent(missing.ToJsonString(), Encoding.UTF8, JsonMediaType)),
            action);
    }

    /// <inheritdoc />
    public async Task LimitTokenRoles(string id)
    {
        var url = $"{AdminUrl}/clients/{id}";
        var client = JsonNode.Parse(await GetStringOrThrow(url))!.AsObject();
        if (client["fullScopeAllowed"]?.GetValue<bool>() != false)
        {
            client["fullScopeAllowed"] = false;
            // Without the secret the update leaves it as it is.
            client.Remove("secret");
            await EnsureSuccess(await _http.PutAsync(url, Json(client)), $"turn off full scope for the client {client["clientId"]}");
        }

        var roles = JsonNode.Parse(await GetStringOrThrow($"{url}/roles"))!.AsArray()
            .Select(role => role!["name"]!.GetValue<string>())
            .ToList();
        if (roles.Count == 0)
            return;
        var scopeId = await GetOrCreateAppRolesScope();
        await AddMissingRoles($"{AdminUrl}/client-scopes/{scopeId}/scope-mappings/clients/{id}", roles, $"{url}/roles",
            $"map the roles of the client {client["clientId"]} into the scope {KeycloakAppClient.AppRolesScope}");
    }

    /// <inheritdoc />
    public async Task AddAppAudience(string clientId)
    {
        var scopeId = await GetOrCreateAppAudiencesScope();
        var mappersUrl = $"{AdminUrl}/client-scopes/{scopeId}/protocol-mappers/models";
        if (AudienceMappers(JsonNode.Parse(await GetStringOrThrow(mappersUrl))!.AsArray()).Any(mapper => mapper.ClientId == clientId))
            return;

        var mapper = new
        {
            name = $"audience {clientId}",
            protocol = "openid-connect",
            protocolMapper = AudienceMapper,
            config = new Dictionary<string, string>
            {
                [IncludedClientAudience] = clientId,
                ["access.token.claim"] = "true",
                ["id.token.claim"] = "false",
                ["introspection.token.claim"] = "true",
                ["lightweight.claim"] = "false",
            },
        };
        var response = await _http.PostAsync(mappersUrl, Json(mapper));
        // Conflict: created in the meantime.
        if (response.StatusCode != HttpStatusCode.Conflict)
            await EnsureSuccess(response, $"add the audience {clientId} to the scope {KeycloakAppClient.AppAudiencesScope}");
    }

    /// <inheritdoc />
    public async Task RemoveAppAudience(string clientId)
    {
        var scopeId = FindScope(await GetStringOrThrow($"{AdminUrl}/client-scopes"), KeycloakAppClient.AppAudiencesScope);
        if (scopeId is null)
            return;

        var mappersUrl = $"{AdminUrl}/client-scopes/{scopeId}/protocol-mappers/models";
        foreach (var (id, _) in AudienceMappers(JsonNode.Parse(await GetStringOrThrow(mappersUrl))!.AsArray())
                     .Where(mapper => mapper.ClientId == clientId && mapper.Id is not null))
        {
            var response = await _http.DeleteAsync($"{mappersUrl}/{id}");
            if (response.StatusCode != HttpStatusCode.NotFound)
                await EnsureSuccess(response, $"remove the audience {clientId} from the scope {KeycloakAppClient.AppAudiencesScope}");
        }
    }

    /// <summary>
    /// The client scope <see cref="KeycloakAppClient.AppAudiencesScope"/>, created on first use, and an optional scope
    /// of the PluginHost's client, which asks for it in the token exchange.
    /// </summary>
    private async Task<string> GetOrCreateAppAudiencesScope()
    {
        var scopesUrl = $"{AdminUrl}/client-scopes";
        var scopeId = FindScope(await GetStringOrThrow(scopesUrl), KeycloakAppClient.AppAudiencesScope);
        if (scopeId is null)
        {
            var scope = new
            {
                name = KeycloakAppClient.AppAudiencesScope,
                description = "Audiences of the gaeco app servers in the tokens the PluginHost exchanges for its plugins",
                protocol = "openid-connect",
                attributes = new Dictionary<string, string>
                {
                    ["include.in.token.scope"] = "false",
                    ["display.on.consent.screen"] = "false",
                },
            };
            var response = await _http.PostAsync(scopesUrl, Json(scope));
            // Conflict: created in the meantime.
            if (response.StatusCode != HttpStatusCode.Conflict)
                await EnsureSuccess(response, $"create the client scope {KeycloakAppClient.AppAudiencesScope}");
            scopeId = FindScope(await GetStringOrThrow(scopesUrl), KeycloakAppClient.AppAudiencesScope)
                ?? throw new KeycloakException($"Client scope {KeycloakAppClient.AppAudiencesScope} not found after creating it");
        }

        var pluginHostClient = await GetClientIdByName(_options.PluginHostClientId)
            ?? throw new KeycloakException($"Client {_options.PluginHostClientId} not found");
        var pluginHostScopesUrl = $"{AdminUrl}/clients/{pluginHostClient}/optional-client-scopes";
        if (FindScope(await GetStringOrThrow(pluginHostScopesUrl), KeycloakAppClient.AppAudiencesScope) is null)
            await EnsureSuccess(
                await _http.PutAsync($"{pluginHostScopesUrl}/{scopeId}", null),
                $"assign the scope {KeycloakAppClient.AppAudiencesScope} to the client {_options.PluginHostClientId}");
        return scopeId;
    }

    /// <inheritdoc />
    public async Task EnsureTokenExchange()
    {
        await _keycloakHelper.AuthenticateClient(_http);

        var shell = await GetClientIdByName(_options.ShellClientId);
        var server = await GetClientIdByName(_options.PluginHostClientId)
            ?? throw new KeycloakException($"Client {_options.PluginHostClientId} not found");
        if (shell is null)
        {
            _logger.LogWarning("The shell's client {ClientId} does not exist; its user tokens cannot be exchanged.",
                _options.ShellClientId);
            return;
        }

        var mappersUrl = $"{AdminUrl}/clients/{shell}/protocol-mappers/models";
        if (!AudienceMappers(JsonNode.Parse(await GetStringOrThrow(mappersUrl))!.AsArray())
                .Any(mapper => mapper.ClientId == _options.PluginHostClientId))
        {
            var mapper = new
            {
                name = $"audience {_options.PluginHostClientId}",
                protocol = "openid-connect",
                protocolMapper = AudienceMapper,
                config = new Dictionary<string, string>
                {
                    [IncludedClientAudience] = _options.PluginHostClientId,
                    ["access.token.claim"] = "true",
                    ["id.token.claim"] = "false",
                    ["introspection.token.claim"] = "true",
                    ["lightweight.claim"] = "false",
                },
            };
            var response = await _http.PostAsync(mappersUrl, Json(mapper));
            // Conflict: created in the meantime.
            if (response.StatusCode != HttpStatusCode.Conflict)
                await EnsureSuccess(response, $"add the audience {_options.PluginHostClientId} to the client {_options.ShellClientId}");
        }

        var appRoles = await GetOrCreateAppRolesScope();
        foreach (var id in new[] { shell, server })
        {
            var defaultScopesUrl = $"{AdminUrl}/clients/{id}/default-client-scopes";
            if (FindScope(await GetStringOrThrow(defaultScopesUrl), KeycloakAppClient.AppRolesScope) is null)
                await EnsureSuccess(
                    await _http.PutAsync($"{defaultScopesUrl}/{appRoles}", null),
                    $"add the client scope {KeycloakAppClient.AppRolesScope} to the client {id}");
        }
    }

    /// <summary>The client scope <see cref="KeycloakAppClient.AppRolesScope"/>, which is created on first use.</summary>
    private async Task<string> GetOrCreateAppRolesScope()
    {
        var scopesUrl = $"{AdminUrl}/client-scopes";
        var existing = FindScope(await GetStringOrThrow(scopesUrl), KeycloakAppClient.AppRolesScope);
        if (existing is not null)
            return existing;

        var scope = new
        {
            name = KeycloakAppClient.AppRolesScope,
            description = "Roles of the gaeco apps in the PluginHost's tokens: the licence (aud) in the user token, the app's roles in the exchanged token",
            protocol = "openid-connect",
            attributes = new Dictionary<string, string>
            {
                ["include.in.token.scope"] = "false",
                ["display.on.consent.screen"] = "false",
            },
        };
        var response = await _http.PostAsync(scopesUrl, Json(scope));
        // Conflict: created in the meantime.
        if (response.StatusCode != HttpStatusCode.Conflict)
            await EnsureSuccess(response, $"create the client scope {KeycloakAppClient.AppRolesScope}");

        return FindScope(await GetStringOrThrow(scopesUrl), KeycloakAppClient.AppRolesScope)
            ?? throw new KeycloakException($"Client scope {KeycloakAppClient.AppRolesScope} not found after creating it");
    }

    /// <inheritdoc />
    public async Task<string?> GetSecret(string id)
    {
        var secret = JsonNode.Parse(await GetStringOrThrow($"{AdminUrl}/clients/{id}/client-secret"))?["value"]?.GetValue<string>();
        return string.IsNullOrEmpty(secret) ? null : secret;
    }

    /// <inheritdoc />
    public async Task SetSecret(string id, string secret)
    {
        var url = $"{AdminUrl}/clients/{id}";
        var client = JsonNode.Parse(await GetStringOrThrow(url))!.AsObject();
        client["secret"] = secret;
        await EnsureSuccess(await _http.PutAsync(url, Json(client)), $"set the secret of the client {client["clientId"]}");
    }

    /// <summary>
    /// Adds client roles to the Admin group
    /// </summary>
    /// <param name="clientId">The ID of the client</param>
    /// <param name="roleNames">Array of role names to add</param>
    /// <returns>True if roles were added successfully, otherwise false</returns>
    private async Task<bool> AddClientRolesToAdminGroup(string clientId, string[] roleNames)
    {
        // Find the Admin group
        var adminGroup = await GetAdminGroup();
        if (adminGroup == null)
        {
            _logger.LogWarning("Admin group not found");
            return false;
        }

        // Get and filter client roles
        var clientRoles = await GetClientRoles(clientId);
        var rolesToAdd = clientRoles?.Where(r => roleNames.Contains(r.Name)).ToList();

        if (rolesToAdd == null || !rolesToAdd.Any())
        {
            _logger.LogWarning("No matching roles found for client: {ClientId}", clientId);
            return false;
        }

        // Add client roles to the Admin group
        var addRolesUrl = $"{_options.Host}/admin/realms/{_options.Realm}/groups/{adminGroup.Id}/role-mappings/clients/{clientId}";
        var jsonContent = new StringContent(
            JsonSerializer.Serialize(rolesToAdd),
            Encoding.UTF8,
            JsonMediaType);

        var response = await _http.PostAsync(addRolesUrl, jsonContent);

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning("Failed to add client roles to Admin group: {ErrorContent}",
                await response.Content.ReadAsStringAsync());
            return false;
        }

        return true;
    }

    /// <summary>
    /// Turns a client role into a composite role by associating other client roles with it.
    /// The parent role then inherits everything the child roles are allowed to do.
    /// </summary>
    /// <param name="clientId">The ID of the client</param>
    /// <param name="parentRoleName">The role that becomes composite (e.g. admin)</param>
    /// <param name="childRoleNames">The roles whose permissions are inherited (e.g. user)</param>
    /// <returns>True if the roles were associated successfully, otherwise false</returns>
    private async Task<bool> AddCompositeClientRoles(string clientId, string parentRoleName, string[] childRoleNames)
    {
        var clientRoles = await GetClientRoles(clientId);

        var parentRole = clientRoles?.FirstOrDefault(r => r.Name == parentRoleName);
        if (parentRole == null)
        {
            _logger.LogWarning("Parent role {RoleName} not found for client {ClientId}",
                parentRoleName, clientId);
            return false;
        }

        var childRoles = clientRoles!.Where(r => childRoleNames.Contains(r.Name)).ToList();
        if (childRoles.Count == 0)
        {
            _logger.LogWarning("No matching child roles found for client: {ClientId}", clientId);
            return false;
        }

        // Keycloak ignores roles that are already associated, so this call is idempotent
        var response = await _http.PostAsync(
            $"{_options.Host}/admin/realms/{_options.Realm}/roles-by-id/{parentRole.Id}/composites",
            new StringContent(JsonSerializer.Serialize(childRoles), Encoding.UTF8, JsonMediaType));

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning("Failed to add composite roles to {RoleName}: {ErrorContent}",
                parentRoleName, await response.Content.ReadAsStringAsync());
            return false;
        }

        return true;
    }

    /// <summary>
    /// Gets the Admin group from Keycloak
    /// </summary>
    /// <returns>The Admin group if found, otherwise null</returns>
    private async Task<Group?> GetAdminGroup()
    {
        var response = await _http.GetAsync($"{_options.Host}/admin/realms/{_options.Realm}/groups");

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning("Error retrieving groups: {ErrorContent}",
                await response.Content.ReadAsStringAsync());
            return null;
        }

        var groups = await JsonSerializer.DeserializeAsync<List<Group>>(
            await response.Content.ReadAsStreamAsync());

        return groups?.FirstOrDefault(g => g.Name == "Admin");
    }

    /// <summary>
    /// Gets the client roles from Keycloak
    /// </summary>
    /// <param name="clientId">The ID of the client</param>
    /// <returns>List of client roles if found, otherwise null</returns>
    private async Task<List<Role>?> GetClientRoles(string clientId)
    {
        var response = await _http.GetAsync(
            $"{_options.Host}/admin/realms/{_options.Realm}/clients/{clientId}/roles");

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning("Error retrieving client roles: {ErrorContent}",
                await response.Content.ReadAsStringAsync());
            return null;
        }

        return await JsonSerializer.DeserializeAsync<List<Role>>(
            await response.Content.ReadAsStreamAsync());
    }
}