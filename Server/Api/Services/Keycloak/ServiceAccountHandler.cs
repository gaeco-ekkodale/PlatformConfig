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

namespace Gaeco.PlatformConfig.Api.Services.Keycloak;

/// <summary>
/// Sets the token of the server's service account on every request of its HttpClient. A request the service refuses
/// with 401 goes once more with a newer token (<see cref="IServiceAccountTokens.RenewAsync"/>); its content is sent
/// again, so it must be repeatable, e.g. a seekable stream.
/// </summary>
public sealed class ServiceAccountHandler(IServiceAccountTokens tokens) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        await tokens.AuthorizeAsync(request, cancellationToken);
        var response = await base.SendAsync(request, cancellationToken);
        if (response.StatusCode != HttpStatusCode.Unauthorized || !await tokens.RenewAsync(request, cancellationToken))
            return response;

        response.Dispose();
        return await base.SendAsync(request, cancellationToken);
    }
}
