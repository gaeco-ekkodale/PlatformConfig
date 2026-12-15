// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Gaeco.PlatformConfig.Api.Services.Models;

/// <summary>
/// Whether the server can pass models on to the Guideline and Ontology Service: healthy once the platform models are
/// imported, degraded when a service refused one of them, unhealthy while the import still waits for the services.
/// Answers at <c>/health/models</c>, not at <c>/health</c>: on a local stack the clients of the services come from the
/// AppOrchestrator's snapshot, and the AppOrchestrator starts only once <c>/health</c> is healthy.
/// </summary>
public sealed class PlatformModelsHealthCheck(PlatformModelImport import) : IHealthCheck
{
    public const string Tag = "models";

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var state = import.State;
        var errors = string.Join(" ", state.Errors);
        return Task.FromResult(state.Status switch
        {
            PlatformModelImportStatus.Imported => HealthCheckResult.Healthy("The platform models are imported."),
            PlatformModelImportStatus.Refused => HealthCheckResult.Degraded($"The platform models are not imported: {errors}"),
            _ => HealthCheckResult.Unhealthy(state.Errors.Count == 0
                ? "The platform models are being imported."
                : $"The platform models are not imported yet: {errors}"),
        });
    }
}
