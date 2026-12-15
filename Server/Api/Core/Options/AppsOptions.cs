// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

namespace Gaeco.PlatformConfig.Api.Core.Options;

/// <summary>
/// Local mode of the app registration: the snapshot creates the clients its containers declare and Keycloak lacks,
/// a backend's with the secret of its label <c>app.client.secret</c>, and <c>PUT /api/apps/{packageId}/models</c> uploads a package's models without the
/// AppOrchestrator. Only in Development; the server refuses to start with it anywhere else.
/// </summary>
public class AppsOptions
{
    public const string SectionName = "Apps";

    /// <summary>True switches local mode on.</summary>
    public bool CreateMissingClients { get; set; }

    /// <summary>Local mode is on: switched on, and the environment is Development.</summary>
    public bool IsLocalMode(IHostEnvironment environment) => CreateMissingClients && environment.IsDevelopment();
}
