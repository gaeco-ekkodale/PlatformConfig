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
/// Commit of a deployment: the package's registration and models become what it declares.
/// </summary>
public class CommitAppDeployment(IAppRegistrationService registrations, IAppModelService models) : EndpointWithoutRequest
{
    public override void Configure()
    {
        Post("apps/{packageId}/deployments/{operationId}/commit");
        AuthSchemes(PlatformKeyAuthentication.Scheme);
        Policies(PlatformKeyAuthentication.Policy);
        Summary(s =>
        {
            s.Summary = "Commits the deployment of a package (AppOrchestrator).";
            s.Description = "The stack runs: removes the roles, service accounts, Kafka scopes, clients and Kafka rights the package no longer declares, uploads the models of the prepare with the package id as owner and archives the ones it no longer declares. Idempotent; a commit again retries the models that failed. Requires the header X-Platform-Key with the registration key.";
            s.Response(204, "Committed.");
            s.Response(404, "The package has no such operation.");
            s.Response(409, "The operation was aborted or superseded.");
            s.Response(502, "The registration is committed, but a model could not be uploaded or archived; commit again or repair in the PlatformConfig.");
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        try
        {
            var packageId = Route<string>("packageId")!;
            var operationId = Route<string>("operationId")!;
            await registrations.CommitAsync(packageId, operationId);
            var failed = await models.CommitAsync(packageId, operationId, ct);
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
