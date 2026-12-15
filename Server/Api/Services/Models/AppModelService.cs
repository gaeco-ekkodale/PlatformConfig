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
using Gaeco.PlatformConfig.Api.Services.Apps;
using Gaeco.PlatformConfig.Domain.Models;
using Gaeco.PlatformConfig.Domain.Repositories;

namespace Gaeco.PlatformConfig.Api.Services.Models;

/// <summary>
/// The models (ontologies and guidelines) the packages bring in their files folder. Prepare checks them, commit
/// uploads them with the package id as owner, abort drops them, and an uninstall archives them: the admin owns them
/// from then on and may delete them. Their content lies in the <see cref="ModelFileStore"/>, streamed from there.
/// </summary>
public interface IAppModelService
{
    /// <summary>
    /// Checks the files of a prepare with the Guideline and Ontology Service. Throws
    /// <see cref="AppRegistrationException"/>: 400 for a file that is no model or cannot be uploaded, 409 for a model
    /// of another owner, 503 for a service that does not answer.
    /// </summary>
    /// <param name="files">Per path relative to the files folder the file in the store.</param>
    Task<List<AppModelFile>> CheckAsync(
        string packageId, string operationId, IReadOnlyDictionary<string, StoredModel> files, CancellationToken ct);

    /// <summary>Keeps the checked files for the commit of the operation, in place of those of an earlier prepare.</summary>
    void Keep(string operationId, List<AppModelFile> files);

    /// <summary>
    /// The models of the package become the files of the operation: new and changed ones are uploaded, the ones the
    /// package no longer declares archived. Idempotent; a failed upload is retried by the next commit or a repair.
    /// </summary>
    /// <returns>What failed, one line each.</returns>
    Task<List<string>> CommitAsync(string packageId, string operationId, CancellationToken ct);

    /// <summary>Drops the files the package received in the operation; nothing was uploaded.</summary>
    void Abort(string packageId, string operationId);

    /// <summary>Archives the models of the package; they stay published and belong to the admin.</summary>
    /// <returns>What failed, one line each.</returns>
    Task<List<string>> UninstallAsync(string packageId, CancellationToken ct);

    /// <summary>Uploads the models of the package the services do not have as declared, and archives what is due.</summary>
    Task<ModelSyncResult> SyncAsync(string packageId, CancellationToken ct);

    /// <summary>
    /// Makes the files the platform's own models (owner <see cref="AppModelService.PlatformOwner"/>), in place of
    /// those it had, and uploads them; the services skip content they have already.
    /// </summary>
    /// <param name="files">Per path relative to the platform's model folder the file in the store.</param>
    Task<ModelSyncResult> ImportPlatformModelsAsync(IReadOnlyDictionary<string, StoredModel> files, CancellationToken ct);

    /// <summary>Removes the files of the store no model and no prepared file refers to.</summary>
    void CollectGarbage();
}

/// <summary>What a sync of the models of a package left undone.</summary>
/// <param name="Errors">What failed, one line each.</param>
/// <param name="Retryable">
/// A service did not answer, failed on its side or refused the server's token (401; its client may not exist yet): the
/// same sync may succeed later.
/// </param>
public sealed record ModelSyncResult(IReadOnlyList<string> Errors, bool Retryable)
{
    public bool Succeeded => Errors.Count == 0;
}

/// <inheritdoc />
public sealed class AppModelService(
    IAppModelRepository repository,
    IModelServiceClient services,
    ModelFileStore store,
    TimeProvider time,
    ILogger<AppModelService> logger) : IAppModelService
{
    /// <summary>The owner of the platform's own models; no package may have this id.</summary>
    public const string PlatformOwner = "platform";

    /// <summary>Package ids that are owners of their own in the services.</summary>
    public static readonly IReadOnlySet<string> ReservedOwners = new HashSet<string>(StringComparer.Ordinal) { PlatformOwner, "admin" };

    /// <summary>One sync per package at a time: each reads the state and writes it back.</summary>
    private static readonly SemaphoreSlim Lock = new(1, 1);

    /// <summary>The kind of a model file by its extension, or null when it is none.</summary>
    public static AppModelKind? KindOf(string path) =>
        path.EndsWith(".ttl", StringComparison.OrdinalIgnoreCase) ? AppModelKind.Ontology
        : path.EndsWith(".guideline", StringComparison.OrdinalIgnoreCase) ? AppModelKind.Guideline
        : null;

    /// <summary>Why the path cannot be a model of a package's model folder; null when it can.</summary>
    public static string? PathError(string path)
    {
        if (KindOf(path) is null)
            return $"{path}: only ontologies (*.ttl) and guidelines (*.guideline) may be in the package's model folder.";
        if (path.Length == 0 || path.StartsWith('/') || path.Split('/').Any(part => part is "" or "." or ".."))
            return $"{path}: the path must be relative to the package's model folder.";
        return null;
    }

    /// <inheritdoc />
    public async Task<List<AppModelFile>> CheckAsync(
        string packageId, string operationId, IReadOnlyDictionary<string, StoredModel> files, CancellationToken ct)
    {
        if (ReservedOwners.Contains(packageId))
            throw new AppRegistrationException(StatusCodes.Status400BadRequest,
                $"The package id '{packageId}' is reserved for the platform.");

        var errors = new List<string>();
        var parsed = new List<AppModelFile>();
        foreach (var (path, stored) in files.OrderBy(f => f.Key, StringComparer.Ordinal))
        {
            if (PathError(path) is { } error)
            {
                errors.Add(error);
                continue;
            }
            parsed.Add(new AppModelFile
            {
                OperationId = operationId,
                PackageId = packageId,
                Path = path,
                Kind = KindOf(path)!.Value,
                Hash = stored.Hash,
                Size = stored.Size,
            });
        }
        if (errors.Count > 0)
            throw new AppRegistrationException(StatusCodes.Status400BadRequest, errors);

        var known = repository.GetModels(packageId).ToDictionary(m => m.Path, StringComparer.Ordinal);
        var conflict = false;
        foreach (var file in parsed)
        {
            ModelCheck check;
            try
            {
                var replaces = file.Kind == AppModelKind.Ontology ? known.GetValueOrDefault(file.Path)?.ModelId : null;
                await using var content = store.OpenRead(file.Hash);
                check = await services.CheckAsync(file.Kind, file.Path, content, packageId, replaces, ct);
            }
            catch (ModelServiceException ex)
            {
                throw new AppRegistrationException(StatusCodes.Status503ServiceUnavailable,
                    $"{file.Path} could not be checked: {ex.Message} Retry the deployment, or abort it.");
            }
            file.Identifier = check.Identifier;
            conflict |= check.OwnerConflict;
            errors.AddRange(check.Problems.Select(problem => $"{file.Path}: {problem}"));
        }
        if (errors.Count > 0)
            throw new AppRegistrationException(
                conflict ? StatusCodes.Status409Conflict : StatusCodes.Status400BadRequest, errors);
        return parsed;
    }

    /// <inheritdoc />
    public void Keep(string operationId, List<AppModelFile> files)
    {
        repository.SetModelFiles(operationId, files);
        repository.Save();
    }

    /// <inheritdoc />
    public async Task<List<string>> CommitAsync(string packageId, string operationId, CancellationToken ct)
    {
        await Lock.WaitAsync(ct);
        try
        {
            var files = repository.GetModelFiles(operationId).Where(f => f.PackageId == packageId).ToList();
            var models = repository.GetModels(packageId).ToDictionary(m => m.Path, StringComparer.Ordinal);
            foreach (var file in files)
            {
                if (!models.TryGetValue(file.Path, out var model))
                {
                    repository.AddModel(model = new AppModel { PackageId = packageId, Path = file.Path, Hash = file.Hash });
                    models[file.Path] = model;
                }
                model.Kind = file.Kind;
                model.Hash = file.Hash;
                model.Size = file.Size;
                model.Identifier = file.Identifier ?? model.Identifier;
                model.Archived = false;
                model.UpdatedAt = time.GetUtcNow();
            }
            var declared = files.Select(f => f.Path).ToHashSet(StringComparer.Ordinal);
            foreach (var model in models.Values.Where(m => !declared.Contains(m.Path) && !m.Archived))
            {
                model.Archived = true;
                model.UpdatedAt = time.GetUtcNow();
            }
            repository.RemoveOtherModelFiles(packageId, operationId);
            repository.Save();

            var result = await SyncLockedAsync(packageId, ct);
            CollectGarbage();
            return [.. result.Errors];
        }
        finally
        {
            Lock.Release();
        }
    }

    /// <inheritdoc />
    public void Abort(string packageId, string operationId)
    {
        repository.RemoveModelFiles(packageId, operationId);
        repository.Save();
        CollectGarbage();
    }

    /// <inheritdoc />
    public async Task<List<string>> UninstallAsync(string packageId, CancellationToken ct)
    {
        await Lock.WaitAsync(ct);
        try
        {
            foreach (var model in repository.GetModels(packageId).Where(m => !m.Archived))
            {
                model.Archived = true;
                model.UpdatedAt = time.GetUtcNow();
            }
            repository.RemoveOtherModelFiles(packageId, string.Empty);
            repository.Save();
            var result = await SyncLockedAsync(packageId, ct);
            CollectGarbage();
            return [.. result.Errors];
        }
        finally
        {
            Lock.Release();
        }
    }

    /// <inheritdoc />
    public async Task<ModelSyncResult> ImportPlatformModelsAsync(IReadOnlyDictionary<string, StoredModel> files, CancellationToken ct)
    {
        await Lock.WaitAsync(ct);
        try
        {
            var models = repository.GetModels(PlatformOwner).ToDictionary(m => m.Path, StringComparer.Ordinal);
            foreach (var (path, stored) in files)
            {
                if (KindOf(path) is not { } kind)
                    continue;
                if (!models.TryGetValue(path, out var model))
                    repository.AddModel(model = new AppModel { PackageId = PlatformOwner, Path = path, Hash = stored.Hash });
                // Uploaded at every start: the services keep unchanged content as it is, and have it again after a reset.
                model.UploadedHash = null;
                model.Kind = kind;
                model.Hash = stored.Hash;
                model.Size = stored.Size;
                model.Archived = false;
                model.UpdatedAt = time.GetUtcNow();
            }
            foreach (var model in models.Values.Where(m => !files.ContainsKey(m.Path) && !m.Archived))
            {
                model.Archived = true;
                model.UpdatedAt = time.GetUtcNow();
            }
            repository.Save();
            var result = await SyncLockedAsync(PlatformOwner, ct);
            CollectGarbage();
            return result;
        }
        finally
        {
            Lock.Release();
        }
    }

    /// <inheritdoc />
    public async Task<ModelSyncResult> SyncAsync(string packageId, CancellationToken ct)
    {
        await Lock.WaitAsync(ct);
        try
        {
            return await SyncLockedAsync(packageId, ct);
        }
        finally
        {
            Lock.Release();
        }
    }

    /// <inheritdoc />
    public void CollectGarbage() => store.CollectGarbage(repository.GetReferencedHashes);

    /// <summary>
    /// Archives the archived models the services still list as the package's, and uploads the others whose content
    /// the services do not have. Ontologies first: the guidelines name their classes.
    /// </summary>
    private async Task<ModelSyncResult> SyncLockedAsync(string packageId, CancellationToken ct)
    {
        var errors = new List<string>();
        var retryable = false;
        var models = repository.GetModels(packageId);
        foreach (var model in models.OrderBy(m => m.Kind == AppModelKind.Ontology ? 0 : 1).ThenBy(m => m.Path, StringComparer.Ordinal))
        {
            try
            {
                if (model.Archived)
                {
                    if (model.ModelId is { } id && model.UploadedHash is not null)
                    {
                        await services.ArchiveAsync(model.Kind, id, ct);
                        model.UploadedHash = null;
                    }
                }
                else if (model.UploadedHash != model.Hash)
                {
                    // The services replace the model of the file's identifier (guideline) or IRI (ontology).
                    await using var content = OpenContent(model);
                    model.ModelId = await services.UploadAsync(model.Kind, model.Path, content, packageId, ct);
                    model.UploadedHash = model.Hash;
                    logger.LogInformation("Uploaded the {Kind} {Path} of {Package}.", model.Kind, model.Path, packageId);
                }
                model.Error = null;
            }
            catch (ModelServiceException ex)
            {
                model.Error = ex.Message;
                errors.Add($"{model.Path}: {ex.Message}");
                retryable |= ex.Status is null or HttpStatusCode.Unauthorized || (int)ex.Status >= 500;
                logger.LogWarning("The {Kind} {Path} of {Package} is not in sync: {Error}", model.Kind, model.Path, packageId, ex.Message);
            }
            model.UpdatedAt = time.GetUtcNow();
        }
        repository.Save();
        return new ModelSyncResult(errors, retryable);
    }

    private Stream OpenContent(AppModel model)
    {
        try
        {
            return store.OpenRead(model.Hash);
        }
        catch (FileNotFoundException)
        {
            throw new ModelServiceException("The server lacks the content of the model; deploy the package again.");
        }
    }
}
