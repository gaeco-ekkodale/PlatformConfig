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
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Gaeco.PlatformConfig.Api.Core.Extensions;
using Gaeco.PlatformConfig.Api.Core.Options;
using Gaeco.PlatformConfig.Api.Services.Apps;
using Gaeco.PlatformConfig.Api.Services.Interfaces.Kafka;

namespace Gaeco.PlatformConfig.Api.Endpoints.Admin;

/// <summary>The use cases to assign: all of them, or those listed; with neither, not set.</summary>
public sealed class PutClientUseCasesRequest
{
    /// <summary>Every use case, also those created later.</summary>
    public bool All { get; set; }

    /// <summary>The use cases, when not <see cref="All"/>.</summary>
    public List<Guid> UseCaseIds { get; set; } = [];
}

/// <summary>Refuses <c>"useCaseIds": null</c>; left out, the list is empty.</summary>
public class PutClientUseCasesValidator : Validator<PutClientUseCasesRequest>
{
    public PutClientUseCasesValidator()
    {
        RuleFor(x => x.UseCaseIds).NotNull().WithMessage("UseCaseIds must be a list.");
    }
}

/// <summary>The client's use cases after the assignment.</summary>
/// <param name="KafkaRightsSet">False when the broker could not be reached; the server sets the rights later.</param>
public sealed record PutClientUseCasesResponse(string ClientId, ClientUseCases UseCases, bool KafkaRightsSet);

/// <summary>Assigns use cases to an app client and sets its Kafka rights on their state topics.</summary>
public class PutClientUseCases(
    IUseCaseAssignmentService assignments,
    IKafkaAccess kafka,
    IAuthorizationService authorization,
    IOptions<AppsOptions> apps,
    IHostEnvironment environment) : Endpoint<PutClientUseCasesRequest, PutClientUseCasesResponse>
{
    public override void Configure()
    {
        Put("apps/clients/{clientId}/usecases");
        // Admins only, checked in the handler: local mode takes no token, like the local upload of models.
        AllowAnonymous();
        Summary(s =>
        {
            s.Summary = "Assigns use cases to an app client.";
            s.Description = "Body { \"all\": bool, \"useCaseIds\": [guid] }: all use cases, or those listed; with neither the assignment is removed: the use cases are not set and the client gets none. The client reads the state topics of its use cases and the event router accepts its batches for them only; the Kafka rights are set before the answer. Requires the role admin of the PlatformConfig client; in local mode (Apps:CreateMissingClients in Development) no token.";
            s.Response<PutClientUseCasesResponse>(200, "The client's use cases now.");
            s.Response(400, "No app client, the event router, an unknown use case, or useCaseIds null.");
            s.Response(403, "The caller is not an admin.");
        });
    }

    public override async Task HandleAsync(PutClientUseCasesRequest req, CancellationToken ct)
    {
        if (!apps.Value.IsLocalMode(environment))
        {
            if (User.Identity?.IsAuthenticated != true)
            {
                await Send.UnauthorizedAsync(ct);
                return;
            }
            if (!(await authorization.AuthorizeAsync(User, AdminPolicy.Name)).Succeeded)
            {
                await Send.ForbiddenAsync(ct);
                return;
            }
        }

        var clientId = Route<string>("clientId") ?? string.Empty;
        try
        {
            var useCases = await assignments.AssignAsync(clientId, req.All, req.UseCaseIds, ct);
            var rightsSet = await kafka.ReconcileAsync();
            await Send.OkAsync(new PutClientUseCasesResponse(clientId, useCases, rightsSet), ct);
        }
        catch (AppRegistrationException ex)
        {
            foreach (var error in ex.Errors)
                AddError(error);
            await Send.ErrorsAsync(ex.StatusCode, ct);
        }
    }
}
