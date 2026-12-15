// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Text.Json.Nodes;
using Gaeco.UseCase.Projection;
using Gaeco.PlatformConfig.Api.Services.Interfaces.Apps;
using Gaeco.PlatformConfig.Api.Services.Interfaces.Kafka;
using Gaeco.PlatformConfig.Api.Services.Interfaces.Keycloak;
using Gaeco.PlatformConfig.Api.Services.Kafka;
using Gaeco.PlatformConfig.Api.Services.Keycloak;
using Gaeco.PlatformConfig.Api.Services.Models;
using Gaeco.PlatformConfig.Domain.Models;
using Gaeco.PlatformConfig.Domain.Repositories;

namespace Gaeco.PlatformConfig.Api.Services.Apps;

/// <summary>The apps of the environment per package: what they declare and what Keycloak, Kafka and the services have.</summary>
/// <param name="UseCases">The use cases an app can be assigned, by name.</param>
public sealed record AppsOverview(
    List<AppPackageStatus> Packages,
    DateTimeOffset? SnapshotReceivedAt,
    string? PluginHostError,
    bool KafkaEnabled,
    List<UseCaseOption> UseCases);

/// <summary>A use case an app can be assigned.</summary>
public sealed record UseCaseOption(Guid Id, string Name, string? Description);

/// <summary>The use cases of a client with Kafka access.</summary>
/// <param name="All">Every use case, also those created later.</param>
/// <param name="UseCaseIds">The use cases, when not <paramref name="All"/>; empty with neither means none.</param>
/// <param name="Assigned">The admin assigned them; false: not set, the client gets none.</param>
/// <param name="Fixed">They cannot be assigned: the event router reads every use case.</param>
public sealed record ClientUseCases(bool All, List<Guid> UseCaseIds, bool Assigned, bool Fixed)
{
    /// <summary>The use cases <paramref name="grants"/> give the client.</summary>
    public static ClientUseCases Of(UseCaseGrants grants, string clientId)
    {
        var grant = grants.For(clientId);
        return new ClientUseCases(grant.All, [.. grant.UseCaseIds], grants.IsAssigned(clientId), UseCaseGrants.IsFixed(clientId));
    }
}

/// <summary>
/// A package: installed, prepared, uninstalled, the platform, or observed: a client started without the AppOrchestrator,
/// each under its own id (see <see cref="AppStatusService.ObservedPackageId"/>).
/// </summary>
public sealed record AppPackageStatus(
    string PackageId,
    string State,
    string? Stack,
    DateTimeOffset? UpdatedAt,
    List<AppClientStatus> Clients,
    List<AppModelStatus> Models,
    List<AppMfeStatus> Mfes,
    List<string> Problems);

/// <summary>A client as the labels declare it (Soll) and as Keycloak and Kafka have it (Ist).</summary>
public sealed record AppClientStatus(
    string ClientId,
    List<string> BackendServices,
    bool Mfe,
    bool Kafka,
    bool Inbox,
    Dictionary<string, string> Roles,
    List<string> Audiences,
    string? InboxTopic,
    bool? Exists,
    bool? Enabled,
    bool? ServiceAccount,
    bool? KafkaScope,
    List<string> MissingRoles,
    List<string> MissingAcls,
    ClientUseCases? UseCases);

/// <summary>A model of the package, with its owner in the service.</summary>
public sealed record AppModelStatus(
    string Path,
    string Kind,
    Guid? ModelId,
    string? Identifier,
    bool Archived,
    bool Uploaded,
    string? Owner,
    string? ArchivedFrom,
    string? Name,
    string? Error);

/// <summary>An MFE container of the last snapshot, by its labels.</summary>
public sealed record AppMfeStatus(
    string? Client,
    string? DisplayName,
    string? Route,
    string? ExposedModule,
    string? ViewerTitle,
    string? State);

/// <summary>Reads the Soll/Ist of the apps for the admin UI and repairs a package.</summary>
public interface IAppStatusService
{
    Task<AppsOverview> GetAsync(CancellationToken ct);

    /// <summary>
    /// Adds what Keycloak, Kafka, the services and the PluginHost lack of what the package declares; removes nothing.
    /// </summary>
    /// <returns>What could not be repaired, one line each.</returns>
    Task<List<string>> RepairAsync(string packageId, CancellationToken ct);
}

/// <inheritdoc />
public sealed class AppStatusService(
    IAppRegistrationRepository registrations,
    IAppModelRepository models,
    IAppRegistrationService registration,
    IAppModelService modelService,
    IModelServiceClient modelServices,
    IKeycloakClientManager keycloak,
    IKafkaAclManager acls,
    IPluginCatalog catalog,
    IAppUseCaseRepository useCases,
    IUseCaseCatalog useCaseCatalog,
    ILogger<AppStatusService> logger) : IAppStatusService
{
    /// <inheritdoc />
    public async Task<AppsOverview> GetAsync(CancellationToken ct)
    {
        var packages = new List<(string PackageId, string State, string? Stack, DateTimeOffset? UpdatedAt, List<AppClient> Clients)>();
        foreach (var r in registrations.GetRegistrations())
            packages.Add((r.PackageId, r.Uninstalled ? "uninstalled" : "installed", r.Stack, r.UpdatedAt, r.Uninstalled ? [] : r.Clients));
        foreach (var d in registrations.GetPreparedDeployments().Where(d => packages.All(p => p.PackageId != d.PackageId)))
            packages.Add((d.PackageId, "prepared", d.Stack, d.UpdatedAt, d.Clients));
        var observed = registrations.GetObservations();
        var deployed = packages.Select(p => p.PackageId).Append(AppModelService.PlatformOwner).ToHashSet(StringComparer.Ordinal);
        foreach (var group in observed.GroupBy(o => ObservedPackageId(o.ClientId, deployed), StringComparer.Ordinal))
            packages.Add((group.Key, group.All(o => PlatformClients.IsHostOrOrchestrator(o.ClientId)) ? "platform" : "observed",
                null, group.Max(o => o.UpdatedAt), [.. group.Select(o => o.Client)]));

        var modelInfos = models.GetModelInfos();
        foreach (var packageId in modelInfos.Select(m => m.PackageId).Distinct().Where(id => packages.All(p => p.PackageId != id)))
            packages.Add((packageId, packageId == AppModelService.PlatformOwner ? "platform" : "uninstalled", null, null, []));

        var problems = new Dictionary<string, List<string>>();
        void Problem(string packageId, string problem)
        {
            if (!problems.TryGetValue(packageId, out var list))
                problems[packageId] = list = [];
            list.Add(problem);
        }

        var serviceModels = new Dictionary<AppModelKind, Dictionary<Guid, ServiceModel>>();
        foreach (var kind in modelInfos.Select(m => m.Kind).Distinct())
        {
            try
            {
                serviceModels[kind] = (await modelServices.ListAsync(kind, ct)).ToDictionary(m => m.Id);
            }
            catch (ModelServiceException ex)
            {
                foreach (var packageId in modelInfos.Where(m => m.Kind == kind).Select(m => m.PackageId).Distinct())
                    Problem(packageId, ex.Message);
            }
        }

        var grants = UseCaseGrants.Read(useCases);
        IReadOnlyList<Confluent.Kafka.Admin.AclBinding> missingAcls = [];
        try
        {
            missingAcls = await acls.MissingAsync(KafkaAccess.Apps(
                registrations.GetRegistrations(), registrations.GetPreparedDeployments(), observed, grants));
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Apps: the Kafka rights could not be read.");
            foreach (var package in packages.Where(p => p.Clients.Any(c => c.Kafka)))
                Problem(package.PackageId, $"Kafka: {ex.Message}");
        }

        var plugins = catalog.Plugins();
        var snapshot = models.GetSnapshot();
        var result = new List<AppPackageStatus>();
        foreach (var package in packages.OrderBy(p => p.PackageId, StringComparer.Ordinal))
        {
            var clients = new List<AppClientStatus>();
            foreach (var client in package.Clients.OrderBy(c => c.ClientId, StringComparer.Ordinal))
            {
                KeycloakAppClient? existing = null;
                var missingRoles = new List<string>();
                var read = false;
                try
                {
                    existing = await keycloak.FindAppClient(client.ClientId);
                    if (existing is not null)
                    {
                        var roles = await keycloak.GetAppClientRoles(existing.Id);
                        missingRoles = [.. client.Roles.Keys.Where(role => !roles.ContainsKey(role))];
                    }
                    read = true;
                }
                catch (Exception ex) when (ex is KeycloakException or HttpRequestException)
                {
                    Problem(package.PackageId, $"Keycloak: {ex.Message}");
                }
                var principal = "User:" + client.ClientId;
                var clientUseCases = client.Kafka ? ClientUseCases.Of(grants, client.ClientId) : null;
                clients.Add(new AppClientStatus(
                    client.ClientId, client.BackendServices, client.Mfe, client.Kafka, client.Inbox, client.Roles, client.Audiences,
                    client.Inbox ? KafkaAppAcls.InboxTopic(client.ClientId) : null,
                    read ? existing is not null : null,
                    read ? existing?.Enabled : null,
                    read ? existing?.ServiceAccount : null,
                    read ? existing?.KafkaScope : null,
                    missingRoles,
                    [.. missingAcls.Where(b => b.Entry.Principal == principal).Select(Describe)],
                    clientUseCases));
            }

            var packageModels = modelInfos.Where(m => m.PackageId == package.PackageId)
                .Select(m =>
                {
                    var listed = m.ModelId is { } id && serviceModels.TryGetValue(m.Kind, out var byId) ? byId.GetValueOrDefault(id) : null;
                    return new AppModelStatus(m.Path, m.Kind.ToString(), m.ModelId, m.Identifier, m.Archived,
                        m.UploadedHash == m.Hash, listed?.Owner, listed?.ArchivedFrom, listed?.Name, m.Error);
                })
                .ToList();

            var clientNames = package.Clients.Select(c => c.ClientId).ToHashSet(StringComparer.Ordinal);
            var mfes = plugins.OfType<JsonObject>()
                .Where(p => Text(p, "client") is { } id && clientNames.Contains(id))
                .Select(p => new AppMfeStatus(Text(p, "client"), Text(p, "displayName"), Text(p, "route"),
                    Text(p, "exposedModule"), Text(p, "viewerTitle") ?? Text(p, "title"), Text(p, "state")))
                .ToList();

            result.Add(new AppPackageStatus(package.PackageId, package.State, package.Stack, package.UpdatedAt,
                clients, packageModels, mfes, problems.GetValueOrDefault(package.PackageId) ?? []));
        }

        var useCaseOptions = (await useCaseCatalog.GetUseCasesAsync(ct)).Select(u => new UseCaseOption(u.UseCaseId, u.Name, u.Description)).ToList();
        return new AppsOverview(result, snapshot?.ReceivedAt, snapshot?.Error, acls.IsEnabled, useCaseOptions);
    }

    /// <inheritdoc />
    public async Task<List<string>> RepairAsync(string packageId, CancellationToken ct)
    {
        var errors = new List<string>();
        if (packageId != AppModelService.PlatformOwner)
            errors.AddRange(await registration.RepairAsync(packageId));
        errors.AddRange((await modelService.SyncAsync(packageId, ct)).Errors);
        try
        {
            await catalog.RepublishAsync(ct);
        }
        catch (PluginHostException ex)
        {
            errors.Add(ex.Message);
        }
        return errors;
    }

    /// <summary>
    /// The package id a client started without the AppOrchestrator is listed under: its client id, the repo name like a
    /// package id; with <see cref="ObservedSuffix"/> when a deployment or the platform has that id, so both stay apart.
    /// Models uploaded locally under the client id are listed with it.
    /// </summary>
    /// <param name="deployed">The package ids of the registrations, the prepared deployments and the platform.</param>
    internal static string ObservedPackageId(string clientId, IReadOnlySet<string> deployed) =>
        deployed.Contains(clientId) ? clientId + ObservedSuffix : clientId;

    /// <summary>Appended to the package id of an observed client named like a deployed package.</summary>
    internal const string ObservedSuffix = " (observed)";

    private static string Describe(Confluent.Kafka.Admin.AclBinding binding) =>
        $"{binding.Entry.Operation} {binding.Pattern.Type} {binding.Pattern.Name}{(binding.Pattern.ResourcePatternType == Confluent.Kafka.Admin.ResourcePatternType.Prefixed ? "*" : string.Empty)}";

    private static string? Text(JsonObject node, string property) =>
        node[property] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}
