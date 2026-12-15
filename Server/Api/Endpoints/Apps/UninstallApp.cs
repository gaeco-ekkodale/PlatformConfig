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
using Gaeco.PlatformConfig.Api.Services.Interfaces.Apps;
using Gaeco.PlatformConfig.Api.Services.Models;

namespace Gaeco.PlatformConfig.Api.Endpoints.Apps;

/// <summary>
/// Uninstall of a package the AppOrchestrator reported removed.
/// </summary>
public class UninstallApp(IAppRegistrationService registrations, IAppModelService models) : EndpointWithoutRequest
{
    public override void Configure()
    {
        Delete("apps/{packageId}");
        AuthSchemes(PlatformKeyAuthentication.Scheme);
        Policies(PlatformKeyAuthentication.Policy);
        Summary(s =>
        {
            s.Summary = "Uninstalls a package (AppOrchestrator).";
            s.Description = "Disables the Keycloak clients of the package (they are not deleted) and revokes their Kafka rights. Its models are archived: they stay published and belong to the admin, who may delete them. Topics stay. Idempotent. Requires the header X-Platform-Key with the registration key.";
            s.Response(204, "Uninstalled.");
            s.Response(502, "The clients are disabled, but a model could not be archived; uninstall again or repair in the PlatformConfig.");
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        try
        {
            var packageId = Route<string>("packageId")!;
            await registrations.UninstallAsync(packageId);
            var failed = await models.UninstallAsync(packageId, ct);
            if (failed.Count == 0)
            {
                await Send.NoContentAsync(ct);
                return;
            }
            foreach (var error in failed)
                AddError(error);
            await Send.ErrorsAsync(StatusCodes.Status502BadGateway, ct);
        }
        catch (AppRegistrationException ex)
        {
            foreach (var error in ex.Errors)
                AddError(error);
            await Send.ErrorsAsync(ex.StatusCode, ct);
        }
    }
}
