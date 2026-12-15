// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using FastEndpoints;
using Gaeco.PlatformConfig.Api.Core.Extensions;
using Gaeco.PlatformConfig.Api.Services.Apps;

namespace Gaeco.PlatformConfig.Api.Endpoints.Admin;

/// <summary>What a repair left undone.</summary>
public sealed record RepairAppResponse(List<string> Errors);

/// <summary>Adds what Keycloak, Kafka, the services and the PluginHost lack of what a package declares.</summary>
public class RepairApp(IAppStatusService status) : EndpointWithoutRequest<RepairAppResponse>
{
    public override void Configure()
    {
        Post("apps/{packageId}/repair");
        Policies(AdminPolicy.Name);
        Summary(s =>
        {
            s.Summary = "Repairs a package.";
            s.Description = "Enables its clients and adds their missing scope kafka, roles and rights, sets the Kafka rights, uploads the models the services lack and passes the MFEs on to the PluginHost again. Creates no client and removes nothing. Requires the role admin of the PlatformConfig client.";
            s.Response<RepairAppResponse>(200, "Repaired; errors lists what is still missing.");
            s.Response(403, "The caller is not an admin.");
        });
    }

    public override async Task HandleAsync(CancellationToken ct) =>
        await Send.OkAsync(new RepairAppResponse(await status.RepairAsync(Route<string>("packageId") ?? string.Empty, ct)), ct);
}
