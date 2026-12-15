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

/// <summary>The apps of the environment per package, declared (Soll) against Keycloak, Kafka and the services (Ist).</summary>
public class GetApps(IAppStatusService status) : EndpointWithoutRequest<AppsOverview>
{
    public override void Configure()
    {
        Get("apps");
        Policies(AdminPolicy.Name);
        Summary(s =>
        {
            s.Summary = "Lists the apps of the environment per package.";
            s.Description = "Per package its clients with roles, Kafka access, inbox, use cases and audiences, its models with their owner in the Guideline or Ontology Service and its MFEs from the last snapshot; for each client what Keycloak and Kafka lack. Also the use cases an app can be assigned. Requires the role admin of the PlatformConfig client.";
            s.Response<AppsOverview>(200, "The apps.");
            s.Response(403, "The caller is not an admin.");
        });
    }

    public override async Task HandleAsync(CancellationToken ct) => await Send.OkAsync(await status.GetAsync(ct), ct);
}
