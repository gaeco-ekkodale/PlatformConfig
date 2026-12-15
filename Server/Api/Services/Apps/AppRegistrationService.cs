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
using Gaeco.PlatformConfig.Api.Services.Interfaces.Apps;
using Gaeco.PlatformConfig.Api.Services.Interfaces.Kafka;
using Gaeco.PlatformConfig.Api.Services.Interfaces.Keycloak;
using Gaeco.PlatformConfig.Api.Services.Kafka;
using Gaeco.PlatformConfig.Api.Services.Keycloak;
using Gaeco.PlatformConfig.Domain.Models;
using Gaeco.PlatformConfig.Domain.Repositories;

namespace Gaeco.PlatformConfig.Api.Services.Apps;

/// <inheritdoc />
public class AppRegistrationService(
    IAppRegistrationRepository repository,
    IKeycloakClientManager keycloak,
    IKafkaAccess kafkaAccess,
    IOptions<AppsOptions> apps,
    IOptions<KeycloakOptions> keycloakOptions,
    IHostEnvironment environment,
    AppClientSecrets clientSecrets,
    TimeProvider time,
    ILogger<AppRegistrationService> logger) : IAppRegistrationService
{
    // One registration call at a time: each reads the state of Keycloak and decides from it.
    private static readonly SemaphoreSlim Lock = new(1, 1);

    /// <summary>Local mode: the snapshot creates missing clients, see <see cref="AppsOptions"/>.</summary>
    private bool CreatesMissingClients => apps.Value.IsLocalMode(environment);

    /// <inheritdoc />
    public async Task<Dictionary<string, Dictionary<string, string>>> PrepareAsync(
        string packageId, string operationId, string stack, IReadOnlyDictionary<string, Dictionary<string, string?>> services)
    {
        if (!AppLabels.IsValidName(packageId))
            throw new AppRegistrationException(StatusCodes.Status400BadRequest,
                $"The package id '{packageId}' may contain only lowercase letters, digits and '-'.");
        var clients = ParseClients(services, out var secrets, secretsRequired: true);
        var sideInboxes = clients.Where(client => client.Inbox && client.ClientId != packageId)
            .Select(client => $"Client {client.ClientId}: {AppLabels.Inbox} belongs on the module's own client {packageId}; " +
                "a side client gets no inbox.")
            .ToList();
        if (sideInboxes.Count > 0)
            throw new AppRegistrationException(StatusCodes.Status400BadRequest, sideInboxes);

        await Lock.WaitAsync();
        try
        {
            var deployment = repository.GetDeployment(operationId);
            if (deployment is not null && deployment.PackageId != packageId)
                throw Conflict($"The operation {operationId} belongs to the package {deployment.PackageId}.");
            if (deployment is not null && deployment.State != AppDeploymentState.Prepared)
                throw Conflict($"The operation {operationId} is {deployment.State.ToString().ToLowerInvariant()} already.");

            var free = FreeClients(packageId, clients);
            if (deployment is null)
            {
                deployment = new AppDeployment
                {
                    OperationId = operationId,
                    PackageId = packageId,
                    Stack = stack,
                    State = AppDeploymentState.Prepared,
                };
                repository.AddDeployment(deployment);
            }
            // The labels of the last prepare count; the additions of all prepares of the operation add up.
            deployment.Stack = stack;
            deployment.Clients = clients;
            foreach (var clientId in free)
            {
                Additions(deployment, clientId).Claimed = true;
                repository.AddOwner(new AppClientOwner { ClientId = clientId, PackageId = packageId });
            }
            // From now on the deployment manages the clients, not the snapshots.
            repository.RemoveObservations(clients.Select(client => client.ClientId));
            Record(deployment);

            // The licences of the new clients reach the user tokens, which every user can exchange.
            await keycloak.EnsureTokenExchange();
            foreach (var client in clients)
                await AddAsync(deployment, client, secrets.GetValueOrDefault(client.ClientId));
            clientSecrets.Declare(secrets);

            if (clients.Any(client => client.Kafka) && !await kafkaAccess.ReconcileAsync())
                throw new AppRegistrationException(StatusCodes.Status503ServiceUnavailable,
                    "The Kafka rights could not be set. Retry the deployment, or abort it.");

            // The services bring their client id and secret themselves.
            return [];
        }
        finally
        {
            Lock.Release();
        }
    }

    /// <inheritdoc />
    public async Task CommitAsync(string packageId, string operationId)
    {
        await Lock.WaitAsync();
        try
        {
            var deployment = repository.GetDeployment(operationId);
            if (deployment is null || deployment.PackageId != packageId)
                throw new AppRegistrationException(StatusCodes.Status404NotFound,
                    $"The package {packageId} has no operation {operationId}.");
            if (deployment.State == AppDeploymentState.Committed)
                return;
            if (deployment.State != AppDeploymentState.Prepared)
                throw Conflict($"The operation {operationId} is {deployment.State.ToString().ToLowerInvariant()} and cannot be committed.");

            foreach (var client in deployment.Clients)
                await RemoveUndeclaredAsync(client);

            var registration = repository.GetRegistration(packageId);
            var prepared = repository.GetPreparedDeployments().Where(d => d.PackageId == packageId).ToList();
            var others = prepared.Where(d => d.OperationId != operationId).ToList();
            var declared = deployment.Clients.Select(client => client.ClientId).ToHashSet();
            var dropped = (registration?.Clients.Select(client => client.ClientId) ?? [])
                .Concat(prepared.SelectMany(d => d.Added.Where(added => added.Created).Select(added => added.ClientId)))
                .Where(clientId => !declared.Contains(clientId))
                .Distinct();
            foreach (var clientId in dropped)
            {
                if (await keycloak.FindAppClient(clientId) is { } existing)
                {
                    await keycloak.DeleteAppClient(existing.Id);
                    await keycloak.RemoveAppAudience(clientId);
                }
            }

            if (registration is null)
                repository.AddRegistration(registration = new AppRegistration { PackageId = packageId, Stack = deployment.Stack });
            registration.Stack = deployment.Stack;
            registration.Clients = deployment.Clients;
            registration.Uninstalled = false;
            registration.UpdatedAt = time.GetUtcNow();
            foreach (var owner in repository.GetOwners(packageId).Where(owner => !declared.Contains(owner.ClientId)))
                repository.RemoveOwner(owner);
            End(deployment, AppDeploymentState.Committed);
            foreach (var other in others)
                End(other, AppDeploymentState.Superseded);
            repository.Save();
            foreach (var ended in prepared)
                clientSecrets.Forget(ended.OperationId);

            await ReconcileKafkaAsync();
        }
        finally
        {
            Lock.Release();
        }
    }

    /// <inheritdoc />
    public async Task AbortAsync(string packageId, string operationId)
    {
        await Lock.WaitAsync();
        try
        {
            var deployment = repository.GetDeployment(operationId);
            if (deployment is null || deployment.PackageId != packageId
                || deployment.State is AppDeploymentState.Aborted or AppDeploymentState.Superseded)
                return;
            if (deployment.State == AppDeploymentState.Committed)
                throw Conflict($"The operation {operationId} is committed and cannot be aborted.");

            // The AppOrchestrator restarts the previous version under the same operation id; its containers then
            // run with the clients the committed registration declares, also when this deployment created them.
            var registered = repository.GetRegistration(packageId) is { Uninstalled: false } registration
                ? registration.Clients.ToDictionary(client => client.ClientId, StringComparer.Ordinal)
                : [];
            foreach (var added in deployment.Added)
                await TakeBackAsync(added, registered.GetValueOrDefault(added.ClientId));
            // The previous version starts again with the secret it knows. After a restart of this server it is unknown.
            foreach (var (clientId, secret) in clientSecrets.ReplacedBy(operationId))
            {
                if (await keycloak.FindAppClient(clientId) is { } existing)
                    await keycloak.SetSecret(existing.Id, secret);
            }

            var kept = (repository.GetRegistration(packageId)?.Clients ?? [])
                .Concat(repository.GetPreparedDeployments()
                    .Where(d => d.PackageId == packageId && d.OperationId != operationId)
                    .SelectMany(d => d.Clients))
                .Select(client => client.ClientId)
                .ToHashSet(StringComparer.Ordinal);
            foreach (var added in deployment.Added.Where(added => added.Claimed && !kept.Contains(added.ClientId)))
            {
                if (repository.GetOwner(added.ClientId) is { } owner && owner.PackageId == packageId)
                    repository.RemoveOwner(owner);
            }

            End(deployment, AppDeploymentState.Aborted);
            repository.Save();
            clientSecrets.Forget(operationId);

            await ReconcileKafkaAsync();
        }
        finally
        {
            Lock.Release();
        }
    }

    /// <inheritdoc />
    public async Task UninstallAsync(string packageId)
    {
        await Lock.WaitAsync();
        try
        {
            var registration = repository.GetRegistration(packageId);
            var prepared = repository.GetPreparedDeployments().Where(d => d.PackageId == packageId).ToList();

            var clientIds = (registration?.Clients ?? [])
                .Concat(prepared.SelectMany(d => d.Clients))
                .Select(client => client.ClientId)
                .Concat(prepared.SelectMany(d => d.Added).Select(added => added.ClientId))
                .Distinct()
                .ToList();
            foreach (var clientId in clientIds)
            {
                if (await keycloak.FindAppClient(clientId) is { Enabled: true } existing)
                {
                    await keycloak.UpdateAppClient(existing.Id, enabled: false, existing.ServiceAccount);
                    await keycloak.RemoveAppAudience(clientId);
                }
            }

            if (registration is not null)
            {
                registration.Uninstalled = true;
                registration.UpdatedAt = time.GetUtcNow();
            }
            foreach (var deployment in prepared)
                End(deployment, AppDeploymentState.Superseded);
            repository.RemoveObservations(clientIds);
            repository.Save();
            foreach (var deployment in prepared)
                clientSecrets.Forget(deployment.OperationId);

            await ReconcileKafkaAsync();
        }
        finally
        {
            Lock.Release();
        }
    }

    /// <inheritdoc />
    public async Task ReconcileSnapshotAsync(IReadOnlyDictionary<string, List<SnapshotLabels>> clients, string? hostProject)
    {
        await Lock.WaitAsync();
        try
        {
            // Per managed client the stacks of the deployments that manage it.
            var managed = repository.GetRegistrations().Where(r => !r.Uninstalled)
                .SelectMany(r => r.Clients.Select(client => (r.Stack, client.ClientId)))
                .Concat(repository.GetPreparedDeployments().SelectMany(d => d.Clients.Select(client => (d.Stack, client.ClientId))))
                .GroupBy(c => c.ClientId, StringComparer.Ordinal)
                .ToDictionary(c => c.Key, c => c.Select(s => s.Stack).ToHashSet(StringComparer.Ordinal), StringComparer.Ordinal);
            var serverClientId = keycloakOptions.Value.ClientId;

            // A binding ends once no container of its project declares the client; another project may then take it.
            foreach (var observation in repository.GetObservations().Where(o => o.Project is not null))
            {
                if (clients.TryGetValue(observation.ClientId, out var declaring) && declaring.Any(l => l.Project == observation.Project))
                    continue;
                logger.LogInformation("Snapshot: no container of the Compose project {Project} declares the client {ClientId}; it is no longer bound to it.",
                    observation.Project, observation.ClientId);
                observation.Project = null;
                observation.UpdatedAt = time.GetUtcNow();
            }

            var kafkaChanged = false;
            var tokenExchangeEnsured = false;
            foreach (var (name, declared) in clients.OrderBy(c => c.Key, StringComparer.Ordinal))
            {
                var labels = declared.Where(l => l.Project is not null).ToList();
                if (labels.Count < declared.Count)
                    logger.LogWarning("Snapshot: the labels of {Services} ({Label} '{Name}') are ignored: their containers were not started by Compose.",
                        string.Join(", ", declared.Where(l => l.Project is null).Select(l => l.Service)), AppLabels.Client, name);

                // Its deployment adds and removes what the client needs; the secret of its stack is kept for the repair.
                if (managed.TryGetValue(name, out var stacks))
                {
                    if (TryParse(name, labels.Where(l => stacks.Contains(l.Project!)), out _, out var managedSecrets, log: false))
                        clientSecrets.Declare(managedSecrets);
                    continue;
                }

                var isServer = name == serverClientId;
                var observation = isServer ? null : repository.GetObservation(name);
                string? project;
                if (isServer)
                    project = hostProject;
                else if (observation?.Project is not null)
                    project = observation.Project;
                else if (labels.Select(l => l.Project).Distinct(StringComparer.Ordinal).ToList() is [_, _, ..] projects)
                {
                    logger.LogWarning("Snapshot: the client {ClientId} is declared from the Compose projects {Projects}; it is bound to none and left out.",
                        name, string.Join(", ", projects));
                    continue;
                }
                else
                    project = labels.FirstOrDefault()?.Project;

                if (labels.Where(l => l.Project != project).Select(l => l.Project).Distinct(StringComparer.Ordinal).ToList() is [_, ..] foreign)
                    logger.LogWarning("Snapshot: the labels of the client {ClientId} from the Compose projects {Projects} are ignored: it changes only from {Project}.",
                        name, string.Join(", ", foreign), project ?? "(none)");
                var own = labels.Where(l => project is not null && l.Project == project).ToList();
                if (own.Count == 0 || !TryParse(name, own, out var client, out var secrets))
                    continue;
                clientSecrets.Declare(secrets);
                var secret = secrets.GetValueOrDefault(client.ClientId);

                // Bound before anything is done in Keycloak; the server's own client is never bound.
                var bound = !isServer && observation?.Project is null;
                if (bound)
                {
                    if (observation is null)
                        repository.AddObservation(new AppObservation
                        {
                            ClientId = client.ClientId, Client = new AppClient { ClientId = client.ClientId },
                            Project = project, UpdatedAt = time.GetUtcNow(),
                        });
                    else
                        observation.Project = project;
                    repository.Save();
                }

                try
                {
                    if (!tokenExchangeEnsured)
                    {
                        await keycloak.EnsureTokenExchange();
                        tokenExchangeEnsured = true;
                    }
                    if (await CompleteAsync(client, secret))
                        kafkaChanged |= Observe(client);
                    else if (bound && observation is null)
                        repository.RemoveObservations([client.ClientId]);
                }
                catch (Exception ex) when (ex is KeycloakException or HttpRequestException)
                {
                    logger.LogWarning(ex, "Snapshot: the client {ClientId} could not be completed.", client.ClientId);
                }
            }
            repository.Save();

            if (kafkaChanged)
                await ReconcileKafkaAsync();
        }
        finally
        {
            Lock.Release();
        }
    }

    /// <summary>Parses the labels a snapshot reports for one value of <c>app.client</c>.</summary>
    /// <returns>False with a log line when they are invalid or declare no single client.</returns>
    private bool TryParse(string name, IEnumerable<SnapshotLabels> labels, out AppClient client,
        out Dictionary<string, string> secrets, bool log = true)
    {
        var services = labels.GroupBy(l => l.Service, StringComparer.Ordinal).ToDictionary(
            service => service.Key, service => service.SelectMany(l => l.Labels).DistinctBy(l => l.Key).ToDictionary(),
            StringComparer.Ordinal);
        client = null!;
        secrets = [];
        try
        {
            if (ParseClients(services, out secrets, snapshot: true) is not [var parsed])
                return false;
            client = parsed;
            return true;
        }
        catch (AppRegistrationException ex)
        {
            if (log)
                logger.LogWarning("Snapshot: the labels of {Services} ({Label} '{Name}') are left out: {Errors}",
                    string.Join(", ", services.Keys), AppLabels.Client, name, ex.Message);
            return false;
        }
    }

    /// <inheritdoc />
    public async Task<List<string>> RepairAsync(string packageId)
    {
        await Lock.WaitAsync();
        try
        {
            var registration = repository.GetRegistration(packageId);
            if (registration is null || registration.Uninstalled)
                return [];

            var errors = new List<string>();
            await keycloak.EnsureTokenExchange();
            foreach (var client in registration.Clients)
            {
                var existing = await keycloak.FindAppClient(client.ClientId);
                if (existing is null)
                {
                    errors.Add($"The client {client.ClientId} is missing in Keycloak. Deploy the package again.");
                    continue;
                }
                await keycloak.UpdateAppClient(existing.Id, enabled: true, existing.ServiceAccount || client.HasBackend);
                // The secret of the last prepare or snapshot; unknown after a restart until the next snapshot.
                if (client.HasBackend && clientSecrets.Declared(client.ClientId) is { } secret
                    && await keycloak.GetSecret(existing.Id) != secret)
                    await keycloak.SetSecret(existing.Id, secret);
                if (client.Kafka && !existing.KafkaScope)
                    await keycloak.AddKafkaScope(existing.Id);
                var missing = await MissingRolesAsync(existing.Id, client);
                await CreateRolesAsync(existing.Id, client, missing);
                await GrantAdminAsync(existing.Id, client, missing);
                await keycloak.LimitTokenRoles(existing.Id);
                if (client.HasBackend)
                {
                    await keycloak.AssignRealmManagementRoles(existing.Id, PlatformServiceAccounts.RealmManagementRoles(client.ClientId));
                    await keycloak.AddAppAudience(client.ClientId);
                }
            }
            if (registration.Clients.Any(client => client.Kafka) && !await kafkaAccess.ReconcileAsync())
                errors.Add("The Kafka rights could not be set; they are retried in the background.");
            return errors;
        }
        catch (Exception ex) when (ex is KeycloakException or HttpRequestException)
        {
            return [$"Keycloak: {ex.Message}"];
        }
        finally
        {
            Lock.Release();
        }
    }

    /// <summary>
    /// Adds to an existing, enabled client what the labels declare and it lacks: the scope "kafka", roles, the role
    /// <c>user</c> for the group Admin, its roles in the PluginHost's tokens instead of full scope, and with a service
    /// account its fixed rights and its audience in the plugin tokens. Sets no secret and creates no service account; in
    /// local mode it creates a missing client first, or adds both to a client created before its backend showed up.
    /// </summary>
    /// <param name="client">The client the labels declare.</param>
    /// <param name="secret">The value of <c>app.client.secret</c>, if its backends name one.</param>
    /// <returns>False when the client is missing or disabled, and nothing was done.</returns>
    private async Task<bool> CompleteAsync(AppClient client, string? secret)
    {
        var existing = await keycloak.FindAppClient(client.ClientId);
        if (existing is null && CreatesMissingClients)
            existing = await CreateLocalAsync(client, secret);
        else if (existing is { Enabled: true, ServiceAccount: false } && CreatesMissingClients && client.HasBackend
                 && secret is not null)
            existing = await AddLocalServiceAccountAsync(existing, client, secret);
        if (existing is not { Enabled: true })
        {
            logger.LogInformation("Snapshot: the client {ClientId} is {State} in Keycloak; skipped.",
                client.ClientId, existing is null ? "missing" : "disabled");
            return false;
        }

        if (client.Kafka && !existing.KafkaScope)
            await keycloak.AddKafkaScope(existing.Id);
        var missing = await MissingRolesAsync(existing.Id, client);
        await CreateRolesAsync(existing.Id, client, missing);
        await GrantAdminAsync(existing.Id, client, missing);
        await keycloak.LimitTokenRoles(existing.Id);
        if (existing.ServiceAccount)
        {
            await keycloak.AssignRealmManagementRoles(existing.Id, PlatformServiceAccounts.RealmManagementRoles(client.ClientId));
            await keycloak.AddAppAudience(client.ClientId);
        }
        return true;
    }

    /// <summary>
    /// Local mode: creates a missing client. With a backend it gets a service account and the secret of
    /// <c>app.client.secret</c>, without that label it is not created; a client of MFEs only gets what the token
    /// exchange needs.
    /// </summary>
    private async Task<KeycloakAppClient?> CreateLocalAsync(AppClient client, string? secret)
    {
        if (client.HasBackend && secret is null)
        {
            logger.LogWarning("Local mode: the backend services of {ClientId} name no {Label}; the client is not created.",
                client.ClientId, AppLabels.Secret);
            return null;
        }

        var id = await keycloak.CreateAppClient(client.ClientId, client.HasBackend, secret);
        logger.LogInformation("Local mode: created the client {ClientId}.", client.ClientId);
        return new KeycloakAppClient(id, Enabled: true, ServiceAccount: client.HasBackend, KafkaScope: false);
    }

    /// <summary>
    /// Local mode: a snapshot can see the MFEs of an app before its backend and create the client without a service
    /// account and with a secret nobody knows. Adds both from <c>app.client.secret</c> once the backend shows up.
    /// </summary>
    private async Task<KeycloakAppClient> AddLocalServiceAccountAsync(KeycloakAppClient existing, AppClient client, string secret)
    {
        await keycloak.UpdateAppClient(existing.Id, enabled: true, serviceAccount: true);
        await keycloak.SetSecret(existing.Id, secret);
        logger.LogInformation("Local mode: added the service account of {ClientId}.", client.ClientId);
        return existing with { ServiceAccount = true };
    }

    /// <summary>Merges the client into what the snapshots reported for it.</summary>
    /// <returns>True when its Kafka rights changed.</returns>
    private bool Observe(AppClient client)
    {
        var observation = repository.GetObservation(client.ClientId);
        if (observation is null)
        {
            repository.AddObservation(new AppObservation { ClientId = client.ClientId, Client = client, UpdatedAt = time.GetUtcNow() });
            return client.Kafka;
        }

        var known = observation.Client;
        var merged = new AppClient
        {
            ClientId = client.ClientId,
            BackendServices = [.. known.BackendServices.Union(client.BackendServices).Order(StringComparer.Ordinal)],
            Mfe = known.Mfe || client.Mfe,
            Kafka = known.Kafka || client.Kafka,
            Inbox = known.Inbox || client.Inbox,
            Roles = known.Roles.Concat(client.Roles).DistinctBy(role => role.Key)
                .OrderBy(role => role.Key, StringComparer.Ordinal).ToDictionary(),
            Audiences = [.. known.Audiences.Union(client.Audiences).Order(StringComparer.Ordinal)],
        };
        observation.Client = merged;
        observation.UpdatedAt = time.GetUtcNow();
        return (known.Kafka, known.Inbox) != (merged.Kafka, merged.Inbox);
    }

    /// <summary>
    /// Adds to the client in Keycloak what the labels declare and it lacks. Each addition is recorded before it is
    /// made, so an abort after a failure in between takes back everything made. A backend's client gets the secret of
    /// <c>app.client.secret</c>; the secret it replaces stays in memory for the abort.
    /// </summary>
    private async Task AddAsync(AppDeployment deployment, AppClient client, string? secret)
    {
        var added = Additions(deployment, client.ClientId);

        var existing = await keycloak.FindAppClient(client.ClientId);
        string id;
        if (existing is null)
        {
            added.Created = true;
            Record(deployment);
            id = await keycloak.CreateAppClient(client.ClientId, client.HasBackend, client.HasBackend ? secret : null);
        }
        else
        {
            id = existing.Id;
            added.Enabled |= !existing.Enabled;
            added.ServiceAccount |= client.HasBackend && !existing.ServiceAccount;
            Record(deployment);
            await keycloak.UpdateAppClient(id, enabled: true, existing.ServiceAccount || client.HasBackend);
            if (client.HasBackend && secret is not null && await keycloak.GetSecret(id) is var current && current != secret)
            {
                if (current is not null)
                    clientSecrets.Replaced(deployment.OperationId, client.ClientId, current);
                await keycloak.SetSecret(id, secret);
            }
        }

        if (client.Kafka && existing is not { KafkaScope: true })
        {
            added.KafkaScope |= existing is not null;
            Record(deployment);
            await keycloak.AddKafkaScope(id);
        }

        var missing = await MissingRolesAsync(id, client);
        if (missing.Count > 0)
        {
            added.Roles = [.. added.Roles.Union(missing)];
            Record(deployment);
            await CreateRolesAsync(id, client, missing);
        }
        await GrantAdminAsync(id, client, missing);
        await keycloak.LimitTokenRoles(id);
        if (client.HasBackend)
        {
            await keycloak.AssignRealmManagementRoles(id, PlatformServiceAccounts.RealmManagementRoles(client.ClientId));
            await keycloak.AddAppAudience(client.ClientId);
        }
    }

    private async Task<List<string>> MissingRolesAsync(string id, AppClient client)
    {
        var roles = await keycloak.GetAppClientRoles(id);
        return [.. client.Roles.Keys.Where(role => !roles.ContainsKey(role))];
    }

    private async Task CreateRolesAsync(string id, AppClient client, List<string> roles)
    {
        foreach (var role in roles)
            await keycloak.CreateAppClientRole(id, role, client.Roles[role]);
    }

    /// <summary>
    /// The group Admin holds the roles the registration created for a plugin and <c>user</c> in any case, also when it
    /// existed before: with it the licence to open the plugin. Assignments are never taken back.
    /// </summary>
    private async Task GrantAdminAsync(string id, AppClient client, List<string> created)
    {
        if (client.Mfe)
            await keycloak.AssignAppClientRolesToAdminGroup(id, [.. created.Union([AppLabels.UserRole]).Order(StringComparer.Ordinal)]);
    }

    /// <summary>Removes from the client what the labels no longer declare.</summary>
    private async Task RemoveUndeclaredAsync(AppClient client)
    {
        var existing = await keycloak.FindAppClient(client.ClientId);
        if (existing is null)
        {
            logger.LogWarning("The client {ClientId} is missing in Keycloak; the next deployment creates it again.", client.ClientId);
            return;
        }

        foreach (var (role, description) in await keycloak.GetAppClientRoles(existing.Id))
        {
            if (!client.Roles.TryGetValue(role, out var declared))
                await keycloak.DeleteAppClientRole(existing.Id, role);
            else if (description != declared)
                await keycloak.UpdateAppClientRole(existing.Id, role, declared);
        }
        if (!client.HasBackend && existing.ServiceAccount)
        {
            await keycloak.UpdateAppClient(existing.Id, existing.Enabled, serviceAccount: false);
            await keycloak.RemoveAppAudience(client.ClientId);
        }
        if (!client.Kafka && existing.KafkaScope)
            await keycloak.RemoveKafkaScope(existing.Id);
    }

    /// <summary>
    /// Takes back what one deployment added to a client. A client the committed registration declares
    /// (<paramref name="registered"/>) stays with its secret and what the registration needs.
    /// </summary>
    private async Task TakeBackAsync(AppClientAdditions added, AppClient? registered)
    {
        var existing = await keycloak.FindAppClient(added.ClientId);
        if (existing is null)
            return;
        if (registered is not null)
        {
            foreach (var role in added.Roles.Where(role => !registered.Roles.ContainsKey(role)))
                await keycloak.DeleteAppClientRole(existing.Id, role);
            if (!registered.Kafka && existing.KafkaScope && (added.KafkaScope || added.Created))
                await keycloak.RemoveKafkaScope(existing.Id);
            if (!registered.HasBackend && existing.ServiceAccount && (added.ServiceAccount || added.Created))
            {
                await keycloak.UpdateAppClient(existing.Id, existing.Enabled, serviceAccount: false);
                await keycloak.RemoveAppAudience(added.ClientId);
            }
            return;
        }
        if (added.Created)
        {
            await keycloak.DeleteAppClient(existing.Id);
            await keycloak.RemoveAppAudience(added.ClientId);
            return;
        }

        foreach (var role in added.Roles)
            await keycloak.DeleteAppClientRole(existing.Id, role);
        if (added.KafkaScope)
            await keycloak.RemoveKafkaScope(existing.Id);
        if (added.Enabled || added.ServiceAccount)
        {
            await keycloak.UpdateAppClient(existing.Id,
                existing.Enabled && !added.Enabled,
                existing.ServiceAccount && !added.ServiceAccount);
            await keycloak.RemoveAppAudience(added.ClientId);
        }
    }

    /// <summary>
    /// The clients the labels declare (<see cref="AppLabels.Parse"/>). The server's own client (Keycloak:ClientId) is
    /// realm admin: a deployment may not declare it, with 400. The snapshot reports it for this server's MFE, which
    /// shares the client; its secret is left out, so no label sets it.
    /// </summary>
    private List<AppClient> ParseClients(
        IReadOnlyDictionary<string, Dictionary<string, string?>> services,
        out Dictionary<string, string> secrets,
        bool secretsRequired = false,
        bool snapshot = false)
    {
        var clients = AppLabels.Parse(services, out secrets, secretsRequired);
        var serverClientId = keycloakOptions.Value.ClientId;
        if (clients.All(client => client.ClientId != serverClientId))
            return clients;
        if (!snapshot)
            throw new AppRegistrationException(StatusCodes.Status400BadRequest,
                $"The client id {serverClientId} is reserved for the PlatformConfig Server.");
        secrets.Remove(serverClientId);
        return clients;
    }

    /// <summary>
    /// The clients no package owns yet; the package claims them. Refuses with 409 a client of another package or of
    /// the platform (<see cref="PlatformClients"/>).
    /// </summary>
    private List<string> FreeClients(string packageId, List<AppClient> clients)
    {
        var free = new List<string>();
        var errors = new List<string>();
        foreach (var clientId in clients.Select(client => client.ClientId))
        {
            if (repository.GetOwner(clientId) is { } owner)
            {
                if (owner.PackageId != packageId)
                    errors.Add($"The client {clientId} belongs to the package {owner.PackageId}; choose another name in {AppLabels.Client}.");
            }
            else if (PlatformClients.IsPlatformClient(clientId, out var platformPackage))
            {
                if (platformPackage is null)
                    errors.Add($"The client {clientId} belongs to the platform; choose another name in {AppLabels.Client}.");
                else if (platformPackage != packageId)
                    errors.Add($"The client {clientId} belongs to the package {platformPackage}; choose another name in {AppLabels.Client}.");
            }
            else
                free.Add(clientId);
        }
        if (errors.Count > 0)
            throw new AppRegistrationException(StatusCodes.Status409Conflict, errors);
        return free;
    }

    private static AppClientAdditions Additions(AppDeployment deployment, string clientId)
    {
        var added = deployment.Added.FirstOrDefault(a => a.ClientId == clientId);
        if (added is null)
            deployment.Added.Add(added = new AppClientAdditions { ClientId = clientId });
        return added;
    }

    /// <summary>A failure does not fail the call: KafkaAccess logs it and KafkaAccessReconciler retries.</summary>
    private Task ReconcileKafkaAsync() => kafkaAccess.ReconcileAsync();

    private void Record(AppDeployment deployment)
    {
        deployment.UpdatedAt = time.GetUtcNow();
        repository.Save();
    }

    private void End(AppDeployment deployment, AppDeploymentState state)
    {
        deployment.State = state;
        deployment.UpdatedAt = time.GetUtcNow();
    }

    private static AppRegistrationException Conflict(string error) => new(StatusCodes.Status409Conflict, error);
}
