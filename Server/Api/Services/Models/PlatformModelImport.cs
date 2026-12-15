// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Microsoft.Extensions.Options;
using Gaeco.PlatformConfig.Api.Core.Options;

namespace Gaeco.PlatformConfig.Api.Services.Models;

/// <summary>
/// Imports the platform's own models (<see cref="ModelsOptions.PlatformModelsFolder"/>, e.g. <c>mont</c>) at start with
/// the owner <c>platform</c>. Retries while a service does not answer or refuses the server's token: first after 2 s,
/// then twice as long each time, at most 60 s. A model a service refuses otherwise is logged and left until the next
/// start. The files go through the <see cref="ModelFileStore"/> as the packages' models do.
/// </summary>
/// <remarks>
/// <see cref="State"/> tells whether the server can pass models on yet: a service accepts its token once that
/// service's client exists, which on a fresh environment can be after the server's start.
/// </remarks>
public class PlatformModelImport(
    IServiceScopeFactory scopes, ModelFileStore store, IOptions<ModelsOptions> options, IHostEnvironment environment,
    ILogger<PlatformModelImport> logger) : BackgroundService
{
    internal static readonly TimeSpan MaxDelay = TimeSpan.FromSeconds(60);

    internal TimeSpan FirstDelay { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>How far the import is.</summary>
    public PlatformModelState State { get; private set; } = new(PlatformModelImportStatus.Pending, []);

    /// <summary>
    /// The model files of the folder, copied into the store, by their path relative to the folder; none when the folder
    /// is missing.
    /// </summary>
    internal static async Task<Dictionary<string, StoredModel>> StoreFolderAsync(
        string folder, ModelFileStore store, ModelLease lease, CancellationToken ct)
    {
        var files = new Dictionary<string, StoredModel>(StringComparer.Ordinal);
        if (!Directory.Exists(folder))
            return files;
        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
                     .Where(file => AppModelService.KindOf(file) is not null))
        {
            await using var content = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 81920,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            files[Path.GetRelativePath(folder, file).Replace('\\', '/')] = await store.SaveAsync(content, lease, ct);
        }
        return files;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var folder = Path.Combine(environment.ContentRootPath, options.Value.PlatformModelsFolder);
        using var lease = store.Lease();
        var files = await StoreFolderAsync(folder, store, lease, stoppingToken);
        if (files.Count == 0)
        {
            logger.LogWarning("No platform models in {Folder}.", folder);
            State = new(PlatformModelImportStatus.Imported, []);
            return;
        }

        var delay = FirstDelay;
        while (!stoppingToken.IsCancellationRequested)
        {
            using (var scope = scopes.CreateScope())
            {
                var result = await scope.ServiceProvider.GetRequiredService<IAppModelService>()
                    .ImportPlatformModelsAsync(files, stoppingToken);
                if (result.Succeeded)
                {
                    logger.LogInformation("Platform models imported: {Files}.", string.Join(", ", files.Keys.Order()));
                    State = new(PlatformModelImportStatus.Imported, []);
                    return;
                }
                if (!result.Retryable)
                {
                    logger.LogError("Platform models not imported: {Errors}", string.Join(" ", result.Errors));
                    State = new(PlatformModelImportStatus.Refused, result.Errors);
                    return;
                }
                State = new(PlatformModelImportStatus.Pending, result.Errors);
                logger.LogWarning("Platform models not imported yet, retrying in {Delay}: {Errors}",
                    delay, string.Join(" ", result.Errors));
            }
            await Task.Delay(delay, stoppingToken);
            delay = delay * 2 < MaxDelay ? delay * 2 : MaxDelay;
        }
    }
}

/// <summary>How far the import of the platform models is.</summary>
public enum PlatformModelImportStatus
{
    /// <summary>Not imported yet; the import retries.</summary>
    Pending,

    /// <summary>Imported, or there are none.</summary>
    Imported,

    /// <summary>A service refused a model; it stays so until the next start.</summary>
    Refused,
}

/// <summary>The status of the import and why it is not done.</summary>
/// <param name="Status">How far the import is.</param>
/// <param name="Errors">What failed in the last attempt, one line each.</param>
public sealed record PlatformModelState(PlatformModelImportStatus Status, IReadOnlyList<string> Errors);
