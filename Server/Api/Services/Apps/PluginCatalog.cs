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
using Gaeco.PlatformConfig.Domain.Repositories;

namespace Gaeco.PlatformConfig.Api.Services.Apps;

/// <summary>
/// The MFEs of the environment: the last snapshot of the AppOrchestrator, which the PluginHost gets with the app
/// servers each client's plugin tokens name in <c>aud</c> (<see cref="PluginAudiences"/>).
/// </summary>
public interface IPluginCatalog
{
    /// <summary>Keeps the MFE containers and the labels of all containers and passes them on to the PluginHost.</summary>
    /// <exception cref="PluginHostException">The PluginHost refused them or did not answer.</exception>
    Task PublishAsync(JsonArray plugins, JsonArray containers, CancellationToken ct);

    /// <summary>Passes the last MFE containers on to the PluginHost again; nothing when there was no snapshot yet.</summary>
    /// <exception cref="PluginHostException">The PluginHost refused them or did not answer.</exception>
    Task RepublishAsync(CancellationToken ct);

    /// <summary>The last MFE containers, empty before the first snapshot.</summary>
    JsonArray Plugins();
}

/// <inheritdoc />
public sealed class PluginCatalog(
    IAppModelRepository snapshots,
    IAppRegistrationRepository registrations,
    IPluginHostClient pluginHost,
    TimeProvider time) : IPluginCatalog
{
    /// <inheritdoc />
    public async Task PublishAsync(JsonArray plugins, JsonArray containers, CancellationToken ct)
    {
        snapshots.SetSnapshot(plugins.ToJsonString(), containers.ToJsonString(), time.GetUtcNow());
        snapshots.Save();
        await SendAsync(plugins, containers, ct);
    }

    /// <inheritdoc />
    public async Task RepublishAsync(CancellationToken ct)
    {
        if (snapshots.GetSnapshot() is { } snapshot)
            await SendAsync(Plugins(), JsonNode.Parse(snapshot.Containers) as JsonArray ?? [], ct);
    }

    /// <inheritdoc />
    public JsonArray Plugins() =>
        snapshots.GetSnapshot() is { } snapshot && JsonNode.Parse(snapshot.Plugins) is JsonArray plugins ? plugins : [];

    private async Task SendAsync(JsonArray plugins, JsonArray containers, CancellationToken ct)
    {
        var registered = registrations.GetRegistrations();
        var prepared = registrations.GetPreparedDeployments();
        var observed = registrations.GetObservations();
        var audiences = ClientIds(plugins)
            .Select(clientId => (clientId, Servers: PluginAudiences.Of(clientId, registered, prepared, observed)))
            .Where(client => client.Servers.Count > 0)
            .ToDictionary(client => client.clientId, client => client.Servers, StringComparer.Ordinal);

        var snapshot = snapshots.GetSnapshot();
        try
        {
            await pluginHost.PutPluginsAsync(plugins, containers, audiences, ct);
            if (snapshot is not null)
                snapshot.Error = null;
        }
        catch (PluginHostException ex)
        {
            if (snapshot is not null)
                snapshot.Error = ex.Message;
            throw;
        }
        finally
        {
            snapshots.Save();
        }
    }

    /// <summary>The client ids of the MFEs with a valid client id in <c>app.client</c>.</summary>
    private static IEnumerable<string> ClientIds(JsonArray plugins) =>
        plugins
            .OfType<JsonObject>()
            .Select(plugin => plugin["client"] is JsonValue value && value.TryGetValue<string>(out var id) ? id : null)
            .OfType<string>()
            .Where(id => AppLabels.ClientIdErrors(id).Count == 0)
            .Distinct(StringComparer.Ordinal);
}
