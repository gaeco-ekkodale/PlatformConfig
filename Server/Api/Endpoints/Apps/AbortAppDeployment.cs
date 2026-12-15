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
/// Abort of a deployment: takes back what its prepare added.
/// </summary>
public class AbortAppDeployment(IAppRegistrationService registrations, IAppModelService models) : EndpointWithoutRequest
{
    public override void Configure()
    {
        Post("apps/{packageId}/deployments/{operationId}/abort");
        AuthSchemes(PlatformKeyAuthentication.Scheme);
        Policies(PlatformKeyAuthentication.Policy);
        Summary(s =>
        {
            s.Summary = "Aborts the deployment of a package (AppOrchestrator).";
            s.Description = "The start or update failed: takes back what the prepares of the operation added (clients it created, roles, Kafka rights) and drops its models, none of which were uploaded. Topics stay. Idempotent; an unknown operation id is no error. Requires the header X-Platform-Key with the registration key.";
            s.Response(204, "Aborted, or nothing to abort.");
            s.Response(409, "The operation is committed.");
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        try
        {
            var packageId = Route<string>("packageId")!;
            var operationId = Route<string>("operationId")!;
            await registrations.AbortAsync(packageId, operationId);
            models.Abort(packageId, operationId);
            await Send.NoContentAsync(ct);
        }
        catch (AppRegistrationException ex)
        {
            foreach (var error in ex.Errors)
                AddError(error);
            await Send.ErrorsAsync(ex.StatusCode, ct);
        }
    }
}
