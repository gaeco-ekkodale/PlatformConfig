// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Gaeco.PlatformConfig.Api.Services.Interfaces.Keycloak;

namespace Gaeco.PlatformConfig.Api.Services.Keycloak;

/// <summary>
/// Sets up the token exchange in Keycloak at startup (<see cref="IKeycloakClientManager.EnsureTokenExchange"/>),
/// so an existing realm gets it with a redeploy of the server. Retries until it succeeds: first after 1 s, then
/// twice as long each time, at most 60 s.
/// </summary>
public class TokenExchangeSetup(IServiceScopeFactory scopes, ILogger<TokenExchangeSetup> logger) : BackgroundService
{
    internal static readonly TimeSpan MaxDelay = TimeSpan.FromSeconds(60);

    internal TimeSpan FirstDelay { get; init; } = TimeSpan.FromSeconds(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var delay = FirstDelay;
        while (true)
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<IKeycloakClientManager>().EnsureTokenExchange();
                return;
            }
            catch (Exception ex) when (ex is KeycloakException or HttpRequestException)
            {
                logger.LogWarning("The token exchange could not be set up in Keycloak, retrying in {Delay}: {Error}",
                    delay, ex.Message);
            }
            await Task.Delay(delay, stoppingToken);
            delay = delay * 2 < MaxDelay ? delay * 2 : MaxDelay;
        }
    }
}
