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
using System.Text.Json;
using System.Text.Json.Nodes;
using FastEndpoints;
using FluentValidation;
using Gaeco.PlatformConfig.Api.Core.Extensions;
using Gaeco.PlatformConfig.Api.Services.Apps;
using Gaeco.PlatformConfig.Api.Services.Interfaces.Apps;

namespace Gaeco.PlatformConfig.Api.Endpoints.Apps;

/// <summary>A container with <c>app.*</c> labels, MFE or not.</summary>
public class SnapshotContainer
{
    /// <summary>The Compose service of the container.</summary>
    public required string Service { get; set; }

    /// <summary>
    /// The Compose project of the container (<c>com.docker.compose.project</c>); null when it was not started by
    /// Compose. Its labels then change no client.
    /// </summary>
    public string? Project { get; set; }

    /// <summary>All <c>app.*</c> labels of the container.</summary>
    public Dictionary<string, string?> Labels { get; set; } = [];
}

public class PutSnapshotRequest
{
    /// <summary>The MFE containers, passed on to the PluginHost unread.</summary>
    public JsonArray? Plugins { get; set; }

    /// <summary>All containers with <c>app.*</c> labels: the clients they declare are completed.</summary>
    public List<SnapshotContainer> Containers { get; set; } = [];

    /// <summary>The Compose project of the platform host's container (this server's stack); null when not started by Compose.</summary>
    public string? HostProject { get; set; }

    /// <summary>
    /// Per value of <c>app.client</c> (empty when missing) the labels of each service per Compose project; the labels
    /// of several containers of a service in a project add up.
    /// </summary>
    public Dictionary<string, List<SnapshotLabels>> LabelsByClient() =>
        Containers
            .Where(c => c is not null)
            .Select(c => (c.Project, c.Service, Labels: c.Labels ?? []))
            .GroupBy(c => c.Labels.GetValueOrDefault(AppLabels.Client) ?? string.Empty, StringComparer.Ordinal)
            .ToDictionary(
                client => client.Key,
                client => client
                    .GroupBy(c => (c.Project, c.Service))
                    .Select(service => new SnapshotLabels(service.Key.Project, service.Key.Service,
                        service.SelectMany(c => c.Labels).DistinctBy(l => l.Key).ToDictionary()))
                    .ToList(),
                StringComparer.Ordinal);
}

/// <summary>Refuses a snapshot without its lists and a container without its service.</summary>
public class PutSnapshotValidator : Validator<PutSnapshotRequest>
{
    public PutSnapshotValidator()
    {
        RuleFor(x => x.Plugins).NotNull().WithMessage("Plugins are required.");
        RuleFor(x => x.Containers).NotNull().WithMessage("Containers must be a list.");
        RuleForEach(x => x.Containers).ChildRules(container =>
            container.RuleFor(c => c.Service).NotEmpty().WithMessage("Service is required."));
    }
}

/// <summary>
/// The AppOrchestrator's snapshot of the environment: completes the clients the labels of all containers declare, each
/// only from the Compose project it is bound to (see <see cref="IAppRegistrationService.ReconcileSnapshotAsync"/>), and passes the MFE containers and the labels of all
/// containers on to the PluginHost, with the app servers each client's plugin tokens name.
/// </summary>
public class PutSnapshot(
    IAppRegistrationService registrations,
    IPluginCatalog catalog,
    ILogger<PutSnapshot> logger)
    : Endpoint<PutSnapshotRequest>
{
    private static readonly JsonSerializerOptions ContainerJson = new(JsonSerializerDefaults.Web);

    public override void Configure()
    {
        Put("snapshot");
        AuthSchemes(PlatformKeyAuthentication.Scheme);
        Policies(PlatformKeyAuthentication.Policy);
        Summary(s =>
        {
            s.Summary = "Applies a snapshot of the environment (AppOrchestrator).";
            s.Description = "The app.* labels of all containers complete their existing Keycloak clients and Kafka rights; nothing is removed, and only local mode creates clients, a backend's with the secret of app.client.secret. A client changes only from the Compose project (project) it is bound to: the first that declares it alone; the server's own client only from hostProject. Once no container of the bound project declares the client (stopped ones still do), a single other project declaring it takes it over. Labels of containers without a project change nothing. The label app.client.secret is neither stored nor passed on. The MFE containers and the labels of all containers go on to the PluginHost (PUT /api/plugins) with the app servers the plugin tokens of each client name. Requires the header X-Platform-Key with the registration key.";
            s.Response(200, "Snapshot was applied.");
            s.Response(400, "Snapshot payload is invalid, or the PluginHost refused the MFE list.");
            s.Response(401, "Missing or invalid token.");
            s.Response(503, "The PluginHost is unavailable; send the snapshot again.");
        });
    }

    public override async Task HandleAsync(PutSnapshotRequest req, CancellationToken ct)
    {
        await registrations.ReconcileSnapshotAsync(req.LabelsByClient(), req.HostProject);
        // The secrets go neither into the stored snapshot nor to the PluginHost.
        foreach (var container in req.Containers ?? [])
            container.Labels?.Remove(AppLabels.Secret);
        try
        {
            var containers = JsonSerializer.SerializeToNode(req.Containers ?? [], ContainerJson) as JsonArray ?? [];
            await catalog.PublishAsync(req.Plugins!, containers, ct);
            await Send.OkAsync(ct);
        }
        catch (PluginHostException ex)
        {
            logger.LogWarning("Snapshot: {Error}", ex.Message);
            AddError(ex.Message);
            await Send.ErrorsAsync(ex.Status is { } status && (int)status < 500 && status != HttpStatusCode.Unauthorized
                ? StatusCodes.Status400BadRequest
                : StatusCodes.Status503ServiceUnavailable, ct);
        }
    }
}
