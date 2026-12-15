// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Gaeco.PlatformConfig.Api.Services.Interfaces.Keycloak;
using Gaeco.PlatformConfig.Domain.Models;
using Gaeco.PlatformConfig.Domain.Repositories;

namespace Gaeco.PlatformConfig.Api.Tests.Services.Apps;

/// <summary>The app clients of a realm, as the registration sees them through <see cref="IKeycloakClientManager"/>.</summary>
internal sealed class FakeKeycloak : IKeycloakClientManager
{
    internal sealed class Client
    {
        public required string Id { get; init; }
        public required string ClientId { get; init; }
        public bool Enabled { get; set; } = true;
        public bool ServiceAccount { get; set; }
        public bool KafkaScope { get; set; }
        public bool Marked { get; set; }
        public string? Secret { get; set; }
        public Dictionary<string, string> Roles { get; } = [];
        public HashSet<string> AdminGroupRoles { get; } = [];
        public HashSet<string> RealmManagementRoles { get; } = [];
        public bool FullScope { get; set; } = true;

        /// <summary>The roles of the client mapped into the scope app-roles.</summary>
        public HashSet<string> AppRolesScope { get; } = [];
    }

    public Dictionary<string, Client> Clients { get; } = [];

    /// <summary>The client ids in the scope app-audiences: the audiences a plugin token may declare.</summary>
    public HashSet<string> Audiences { get; } = [];

    /// <summary>A client as the realm export or an earlier version left it.</summary>
    public Client Add(string clientId, string? secret = null, bool serviceAccount = false, bool kafka = false, params string[] roles)
    {
        var client = new Client
        {
            Id = "id-" + clientId,
            ClientId = clientId,
            Secret = secret,
            ServiceAccount = serviceAccount,
            KafkaScope = kafka,
        };
        foreach (var role in roles)
            client.Roles[role] = string.Empty;
        Clients[clientId] = client;
        return client;
    }

    private Client ById(string id) => Clients.Values.Single(c => c.Id == id);

    public Task<KeycloakAppClient?> FindAppClient(string clientId) =>
        Task.FromResult(Clients.TryGetValue(clientId, out var c)
            ? new KeycloakAppClient(c.Id, c.Enabled, c.ServiceAccount, c.KafkaScope)
            : null);

    public Task<string> CreateAppClient(string clientId, bool serviceAccount, string? secret = null)
    {
        var client = Add(clientId, secret ?? $"generated-{clientId}", serviceAccount);
        client.Marked = true;
        return Task.FromResult(client.Id);
    }

    public Task UpdateAppClient(string id, bool enabled, bool serviceAccount)
    {
        var client = ById(id);
        client.Enabled = enabled;
        client.ServiceAccount = serviceAccount;
        client.Marked = true;
        return Task.CompletedTask;
    }

    public Task DeleteAppClient(string id)
    {
        Clients.Remove(ById(id).ClientId);
        return Task.CompletedTask;
    }

    public Task AddKafkaScope(string id)
    {
        ById(id).KafkaScope = true;
        return Task.CompletedTask;
    }

    public Task RemoveKafkaScope(string id)
    {
        ById(id).KafkaScope = false;
        return Task.CompletedTask;
    }

    public Task<Dictionary<string, string>> GetAppClientRoles(string id) =>
        Task.FromResult(new Dictionary<string, string>(ById(id).Roles));

    public Task CreateAppClientRole(string id, string role, string description)
    {
        ById(id).Roles[role] = description;
        return Task.CompletedTask;
    }

    public Task UpdateAppClientRole(string id, string role, string description)
    {
        ById(id).Roles[role] = description;
        return Task.CompletedTask;
    }

    public Task DeleteAppClientRole(string id, string role)
    {
        var client = ById(id);
        client.Roles.Remove(role);
        client.AdminGroupRoles.Remove(role);
        client.AppRolesScope.Remove(role);
        return Task.CompletedTask;
    }

    public Task AssignAppClientRolesToAdminGroup(string id, IReadOnlyCollection<string> roles)
    {
        ById(id).AdminGroupRoles.UnionWith(roles);
        return Task.CompletedTask;
    }

    public Task AssignRealmManagementRoles(string id, IReadOnlyCollection<string> roles)
    {
        var client = ById(id);
        Assert.True(client.ServiceAccount, "Only a service account can hold roles.");
        client.RealmManagementRoles.UnionWith(roles);
        return Task.CompletedTask;
    }

    public Task LimitTokenRoles(string id)
    {
        var client = ById(id);
        client.FullScope = false;
        client.AppRolesScope.UnionWith(client.Roles.Keys);
        return Task.CompletedTask;
    }

    /// <summary>How often the registration set up the token exchange.</summary>
    public int TokenExchangeEnsured { get; private set; }

    public Task EnsureTokenExchange()
    {
        TokenExchangeEnsured++;
        return Task.CompletedTask;
    }

    public Task AddAppAudience(string clientId)
    {
        Audiences.Add(clientId);
        return Task.CompletedTask;
    }

    public Task RemoveAppAudience(string clientId)
    {
        Audiences.Remove(clientId);
        return Task.CompletedTask;
    }

    public Task<string?> GetSecret(string id) => Task.FromResult(ById(id).Secret);

    public Task SetSecret(string id, string secret)
    {
        ById(id).Secret = secret;
        return Task.CompletedTask;
    }

    public Task<string?> CreateClientWithTokenExchange(string clientName) => throw new NotSupportedException();
    public Task<string?> CreateClient(string clientName) => throw new NotSupportedException();
    public Task<string?> GetClientIdByName(string clientName) => throw new NotSupportedException();
    public Task CreateClientRoles(string clientId, string[] roleNames) => throw new NotSupportedException();
    public Task<bool> CheckIfClientRoleExists(string clientId, string roleName) => throw new NotSupportedException();
    public Task<bool> EnableKafkaLogin(string clientName) => throw new NotSupportedException();
    public Task<bool> DeleteClient(string clientName) => throw new NotSupportedException();
}

/// <summary>The registrations in memory; the objects are the stored state.</summary>
internal sealed class FakeAppRegistrations : IAppRegistrationRepository
{
    public List<AppRegistration> Registrations { get; } = [];
    public List<AppDeployment> Deployments { get; } = [];
    public List<AppObservation> Observations { get; } = [];
    public List<AppClientOwner> Owners { get; } = [];

    public AppRegistration? GetRegistration(string packageId) => Registrations.FirstOrDefault(r => r.PackageId == packageId);
    public List<AppRegistration> GetRegistrations() => [.. Registrations];
    public AppDeployment? GetDeployment(string operationId) => Deployments.FirstOrDefault(d => d.OperationId == operationId);
    public List<AppDeployment> GetPreparedDeployments() => [.. Deployments.Where(d => d.State == AppDeploymentState.Prepared)];
    public AppObservation? GetObservation(string clientId) => Observations.FirstOrDefault(o => o.ClientId == clientId);
    public List<AppObservation> GetObservations() => [.. Observations];
    public void AddObservation(AppObservation observation) => Observations.Add(observation);
    public void RemoveObservations(IEnumerable<string> clientIds)
    {
        var ids = clientIds.ToHashSet();
        Observations.RemoveAll(o => ids.Contains(o.ClientId));
    }
    public AppClientOwner? GetOwner(string clientId) => Owners.FirstOrDefault(o => o.ClientId == clientId);
    public List<AppClientOwner> GetOwners(string packageId) => [.. Owners.Where(o => o.PackageId == packageId)];
    public void AddOwner(AppClientOwner owner) => Owners.Add(owner);
    public void RemoveOwner(AppClientOwner owner) => Owners.Remove(owner);
    public void AddRegistration(AppRegistration registration) => Registrations.Add(registration);
    public void AddDeployment(AppDeployment deployment) => Deployments.Add(deployment);
    public void Save()
    {
    }
}
