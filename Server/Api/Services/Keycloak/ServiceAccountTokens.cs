// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Net.Http.Headers;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using Gaeco.PlatformConfig.Api.Core.Options;

namespace Gaeco.PlatformConfig.Api.Services.Keycloak;

/// <summary>The access token of the server's own service account, for the services it calls.</summary>
public interface IServiceAccountTokens
{
    /// <summary>Sets the server's token on the request.</summary>
    Task AuthorizeAsync(HttpRequestMessage request, CancellationToken ct);

    /// <summary>
    /// Sets a newer token on a request a service refused with 401: a new one from Keycloak when the request carries
    /// the cached token, else the cached one. A token names the audiences of the clients that existed when Keycloak
    /// issued it, so one cached before a service's client was created is refused by that service.
    /// </summary>
    /// <returns>True when the request carries another token now.</returns>
    Task<bool> RenewAsync(HttpRequestMessage request, CancellationToken ct);
}

/// <summary>
/// Client credentials of <see cref="KeycloakOptions.ClientId"/>; cached until shortly before they expire or a service
/// refuses them, never logged.
/// </summary>
public sealed class ServiceAccountTokens(
    IHttpClientFactory httpClientFactory, IOptions<KeycloakOptions> options, TimeProvider time) : IServiceAccountTokens
{
    private static readonly TimeSpan RenewBefore = TimeSpan.FromSeconds(30);

    private readonly SemaphoreSlim _lock = new(1, 1);
    private (string Token, DateTimeOffset ExpiresAt)? _token;

    public async Task AuthorizeAsync(HttpRequestMessage request, CancellationToken ct) =>
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await GetAsync(refused: null, ct));

    public async Task<bool> RenewAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var refused = request.Headers.Authorization?.Parameter;
        var token = await GetAsync(refused, ct);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return token != refused;
    }

    /// <param name="refused">A token a service refused; it is not handed out again.</param>
    private async Task<string> GetAsync(string? refused, CancellationToken ct)
    {
        await _lock.WaitAsync(ct);
        try
        {
            if (_token is { } cached && cached.Token != refused && cached.ExpiresAt - RenewBefore > time.GetUtcNow())
                return cached.Token;

            var keycloak = options.Value;
            using var response = await httpClientFactory.CreateClient("KeycloakClient").PostAsync(
                $"{keycloak.Host}/realms/{keycloak.Realm}/protocol/openid-connect/token",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["grant_type"] = "client_credentials",
                    ["client_id"] = keycloak.ClientId,
                    ["client_secret"] = keycloak.ClientSecret,
                }), ct);
            if (!response.IsSuccessStatusCode)
                throw new KeycloakException(
                    $"The service account {keycloak.ClientId} could not sign in: {response.StatusCode} - {await response.Content.ReadAsStringAsync(ct)}");

            var token = await response.Content.ReadFromJsonAsync<Token>(ct);
            if (string.IsNullOrEmpty(token?.AccessToken))
                throw new KeycloakException("Keycloak answered without a token.");
            _token = (token.AccessToken, time.GetUtcNow().AddSeconds(token.ExpiresIn));
            return token.AccessToken;
        }
        finally
        {
            _lock.Release();
        }
    }

    private sealed record Token(
        [property: JsonPropertyName("access_token")] string AccessToken,
        [property: JsonPropertyName("expires_in")] int ExpiresIn);
}
