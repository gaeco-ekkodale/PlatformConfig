// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

namespace Gaeco.PlatformConfig.Api.Services.Interfaces.Keycloak;

/// <summary>
/// Interface for managing Keycloak client operations including creation, configuration, and token exchange
/// </summary>
public interface IKeycloakClientManager
{
    /// <summary>
    /// Creates a new Keycloak client with token exchange capability and optional roles
    /// </summary>
    /// <param name="clientName">Name of the client to create</param>
    /// <returns>The ID of the created client, or null if creation failed</returns>
    Task<string?> CreateClientWithTokenExchange(string clientName);

    /// <summary>
    /// Creates a basic OpenID Connect client
    /// </summary>
    /// <param name="clientName">The name of the client to create</param>
    /// <returns>The ID of the created client, or null if creation failed</returns>
    Task<string?> CreateClient(string clientName);

    /// <summary>
    /// Gets a client ID by name
    /// </summary>
    /// <param name="clientName">The name of the client</param>
    /// <returns>The client ID if found, otherwise null</returns>
    Task<string?> GetClientIdByName(string clientName);

    /// <summary>
    /// Creates roles for a client
    /// </summary>
    /// <param name="clientId">The ID of the client</param>
    /// <param name="roleNames">Array of role names to create</param>
    /// <returns>A task representing the asynchronous operation</returns>
    Task CreateClientRoles(string clientId, string[] roleNames);

    /// <summary>
    /// Checks if a client role exists
    /// </summary>
    /// <param name="clientId">The ID of the client</param>
    /// <param name="roleName">The name of the role to check</param>
    /// <returns>True if the role exists, otherwise false</returns>
    Task<bool> CheckIfClientRoleExists(string clientId, string roleName);

    /// <summary>
    /// Lets the client log in to Kafka: enables its service account and assigns it the
    /// optional client scope "kafka", which is created on first use.
    /// </summary>
    /// <param name="clientName">The name of the client (plugin ID)</param>
    /// <returns>False when the client does not exist</returns>
    Task<bool> EnableKafkaLogin(string clientName);

    /// <summary>
    /// Deletes a Keycloak client by client name.
    /// </summary>
    /// <param name="clientName">The configured client name (plugin ID)</param>
    /// <returns>True when operation succeeded; false when client was not found or delete failed</returns>
    Task<bool> DeleteClient(string clientName);

    /// <summary>
    /// The client of an app, or null when it does not exist. Signs in to the admin API, so it comes
    /// before the other app client calls.
    /// </summary>
    /// <param name="clientId">The client id, e.g. core-use-case</param>
    Task<KeycloakAppClient?> FindAppClient(string clientId);

    /// <summary>
    /// Creates the confidential client of an app, enabled, with a service account when a backend belongs to it.
    /// Keycloak generates its secret unless one is given.
    /// </summary>
    /// <returns>The internal id of the client</returns>
    Task<string> CreateAppClient(string clientId, bool serviceAccount, string? secret = null);

    /// <summary>
    /// Sets whether the client and its service account are enabled and marks it as an app client
    /// (<see cref="KeycloakAppClient.AppAttribute"/>). Writes nothing when all is so already.
    /// </summary>
    /// <param name="id">The internal id of the client</param>
    Task UpdateAppClient(string id, bool enabled, bool serviceAccount);

    /// <summary>Deletes the client with its secret and roles. A client that is gone already is no error.</summary>
    Task DeleteAppClient(string id);

    /// <summary>Gives the client the optional scope "kafka", which is created on first use.</summary>
    Task AddKafkaScope(string id);

    /// <summary>Takes the scope "kafka" from the client.</summary>
    Task RemoveKafkaScope(string id);

    /// <summary>The roles of the client by name, with their descriptions (empty when none).</summary>
    Task<Dictionary<string, string>> GetAppClientRoles(string id);

    /// <summary>Creates a client role.</summary>
    Task CreateAppClientRole(string id, string role, string description);

    /// <summary>Sets the description of a client role.</summary>
    Task UpdateAppClientRole(string id, string role, string description);

    /// <summary>Deletes a client role, and with it its assignments. A role that is gone already is no error.</summary>
    Task DeleteAppClientRole(string id, string role);

    /// <summary>Assigns client roles to the group Admin, which thereby holds the licence for the plugin.</summary>
    Task AssignAppClientRolesToAdminGroup(string id, IReadOnlyCollection<string> roles);

    /// <summary>
    /// Assigns roles of the client <c>realm-management</c> to the client's service account and maps them into the
    /// client's scope, so they reach its token, and adds the client scope <c>kc-admin-api</c> where the realm has it;
    /// what is there already stays. The client needs its service account enabled.
    /// </summary>
    /// <param name="id">The internal id of the client</param>
    /// <param name="roles">The role names, e.g. <c>query-groups</c></param>
    Task AssignRealmManagementRoles(string id, IReadOnlyCollection<string> roles);

    /// <summary>
    /// Turns off full scope for the client, so its tokens carry only its own roles and its scope mappings, and maps
    /// its roles into the client scope <see cref="KeycloakAppClient.AppRolesScope"/>, which is created on first use.
    /// Writes nothing that is so already.
    /// </summary>
    /// <param name="id">The internal id of the client</param>
    Task LimitTokenRoles(string id);

    /// <summary>
    /// Makes the client available as audience of the plugin tokens that declare it: an audience mapper for it in the
    /// client scope <see cref="KeycloakAppClient.AppAudiencesScope"/>, which is created on first use as optional scope
    /// of the PluginHost's client. Writes nothing that is so already.
    /// </summary>
    /// <param name="clientId">The client id, e.g. core-use-case</param>
    Task AddAppAudience(string clientId);

    /// <summary>Takes the client's audience mapper out of <see cref="KeycloakAppClient.AppAudiencesScope"/>.</summary>
    /// <param name="clientId">The client id, e.g. core-use-case</param>
    Task RemoveAppAudience(string clientId);

    /// <summary>
    /// Sets up what the token exchange needs for every user: the shell's client gets an audience mapper for the
    /// PluginHost's client, which Keycloak requires in the subject token, and both get the client scope
    /// <see cref="KeycloakAppClient.AppRolesScope"/> as default scope, so the user token names the apps the user
    /// holds roles of (the licences) and the exchanged token carries them. Writes nothing that is so already.
    /// </summary>
    Task EnsureTokenExchange();

    /// <summary>The client's secret; <c>null</c> when it has none.</summary>
    Task<string?> GetSecret(string id);

    /// <summary>Sets the client's secret; the package brings it in <c>app.client.secret</c>.</summary>
    Task SetSecret(string id, string secret);
}

/// <summary>The Keycloak client of an app.</summary>
/// <param name="Id">The internal id</param>
/// <param name="Enabled">Whether the client is enabled</param>
/// <param name="ServiceAccount">Whether its service account is enabled</param>
/// <param name="KafkaScope">Whether it has the optional scope "kafka"</param>
public sealed record KeycloakAppClient(string Id, bool Enabled, bool ServiceAccount, bool KafkaScope)
{
    /// <summary>The client attribute that marks the clients of the apps.</summary>
    public const string AppAttribute = "gaeco.app";

    /// <summary>
    /// The client scope with the roles of all apps. The PluginHost's clients have it as default scope: their user
    /// token gets the licences (aud), the exchanged token the app's roles.
    /// </summary>
    public const string AppRolesScope = "app-roles";

    /// <summary>
    /// The client scope with an audience mapper for each app client with a backend, an optional scope of the
    /// PluginHost's server client. The token exchange asks for it when the plugin declares other app servers, so its
    /// token carries the audiences these servers check.
    /// </summary>
    public const string AppAudiencesScope = "app-audiences";

}