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
using Gaeco.PlatformConfig.Api.Core.Extensions;
using Gaeco.PlatformConfig.Api.Services.Interfaces.Keycloak;

namespace Gaeco.PlatformConfig.Api.Endpoints.Clients;

/// <summary>
/// Request payload for creating a new Keycloak client.
/// </summary>
public class CreateClientRequest
{
    /// <summary>Name of the Keycloak client to create (passed as query parameter).</summary>
    public string ClientName { get; set; } = string.Empty;
}

public class CreateClientValidator : Validator<CreateClientRequest>
{
    public CreateClientValidator()
    {
        // As plugin ids.
        RuleFor(x => x.ClientName)
            .NotEmpty().WithMessage("ClientName is required.")
            .Matches(@"^[a-z0-9\-]+$").WithMessage("ClientName must be lowercase alphanumeric with dashes only.");
    }
}

/// <summary>
/// Creates a client in Keycloak for a plugin registered by hand.
/// </summary>
public class CreateClientEndpoint(IKeycloakClientManager keycloakClientManager)
    : Endpoint<CreateClientRequest, string>
{
    public override void Configure()
    {
        Post("clients");
        Policies(AdminPolicy.Name);
        Summary(s =>
        {
            s.Summary = "Creates a new client in the identity provider system.";
            s.Description = "Creates a new Keycloak client with the roles admin and user, the role admin for the group Admin and its roles in the scope app-roles. For a plugin registered by hand; the AppOrchestrator registers the clients of the packages it deploys. Requires the role admin of the PlatformConfig client.";
            s.Response<string>(200, "Returns the ID of the created client.");
            s.Response(401, "The caller is not authenticated.");
            s.Response(403, "The caller does not have the required admin permissions.");
        });
    }

    public override async Task HandleAsync(CreateClientRequest req, CancellationToken ct)
    {
        var clientId = await keycloakClientManager.CreateClientWithTokenExchange(req.ClientName);
        await Send.OkAsync(clientId ?? string.Empty, ct);
    }
}
