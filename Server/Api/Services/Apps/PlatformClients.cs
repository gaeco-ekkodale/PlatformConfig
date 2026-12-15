// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

namespace Gaeco.PlatformConfig.Api.Services.Apps;

/// <summary>
/// The clients of the platform, those of the gaeco realm export, pre-assigned to their packages: only that package
/// may deploy them. No package deploys the PluginHost's clients and <c>app-orchestrator</c>, the AppOrchestrator's:
/// only the snapshot completes them.
/// </summary>
public static class PlatformClients
{
    private static readonly Dictionary<string, string?> Packages = new(StringComparer.Ordinal)
    {
        ["core-access"] = "core-access",
        ["core-event-router"] = "core-event-router",
        ["core-guideline"] = "core-guideline",
        ["core-homepage"] = "core-homepage",
        ["core-instance"] = "core-instance",
        ["core-ontology"] = "core-ontology",
        ["core-platform-config"] = PlatformConfigPackage,
        ["core-use-case"] = "core-use-case",
        ["core-plugin-host-client"] = null,
        ["core-plugin-host-server"] = null,
        ["app-orchestrator"] = null,
    };

    /// <summary>The package of this server, which runs the platform host and does not register with itself.</summary>
    private const string PlatformConfigPackage = "core-platform-config";

    /// <summary>Whether the client is the platform's.</summary>
    /// <param name="clientId">The client id.</param>
    /// <param name="packageId">The package it is pre-assigned to; null when no package may deploy it.</param>
    public static bool IsPlatformClient(string clientId, out string? packageId) =>
        Packages.TryGetValue(clientId, out packageId);

    /// <summary>
    /// Whether no deployment registers the client: the platform host's own, since the package that runs the host
    /// does not register with itself, and the AppOrchestrator's. Only the snapshot reports them.
    /// </summary>
    public static bool IsHostOrOrchestrator(string clientId) =>
        Packages.TryGetValue(clientId, out var packageId) && packageId is null or PlatformConfigPackage;
}
