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
using Microsoft.Extensions.Options;
using Gaeco.PlatformConfig.Api.Core.Options;
using Gaeco.PlatformConfig.Api.Services.Apps;
using Gaeco.PlatformConfig.Api.Services.Models;
using Gaeco.PlatformConfig.Domain.Repositories;

namespace Gaeco.PlatformConfig.Api.Endpoints.Apps;

/// <summary>A model file of a local upload and what became of it.</summary>
/// <param name="Path">The path relative to the package's model folder.</param>
/// <param name="Kind"><c>Ontology</c> or <c>Guideline</c>.</param>
/// <param name="Status"><c>uploaded</c>, or <c>unchanged</c> when the service had the content already.</param>
public record LocalModelFile(string Path, string Kind, string Status);

public class PutLocalModelsResponse
{
    public string PackageId { get; set; } = string.Empty;

    /// <summary>The files of the request.</summary>
    public List<LocalModelFile> Files { get; set; } = [];

    /// <summary>The package's models the request no longer declares; they were archived.</summary>
    public List<string> Archived { get; set; } = [];
}

/// <summary>
/// Local mode: the models of a package's folder <c>gaeco/</c>, uploaded by the developer as a deployment would, prepare
/// and commit in one call.
/// </summary>
public class PutLocalModels(
    IAppModelService models,
    IAppModelRepository repository,
    ModelFileStore store,
    IOptions<AppsOptions> apps,
    IHostEnvironment environment) : EndpointWithoutRequest<PutLocalModelsResponse>
{
    public override void Configure()
    {
        Put("apps/{packageId}/models");
        AllowAnonymous();
        AllowFileUploads(dontAutoBindFormData: true);
        MaxRequestBodySize(ModelForm.MaxRequestBytes);
        Summary(s =>
        {
            s.Summary = "Uploads the models of a package (local mode only).";
            s.Description = "multipart/form-data, one file per model; the field name is the path below the package's folder gaeco/ (e.g. mont-aas.ttl or sub/x.guideline), else the file name counts. Checks and commits the files as a deployment of the package does: the package id is the owner, unchanged content is not uploaded again, and the package's models the request no longer declares are archived. Exists only in local mode (Apps:CreateMissingClients in Development), else 404. Without a token: local mode binds the port to 127.0.0.1. At most 1 GB per model.";
            s.Response<PutLocalModelsResponse>(200, "Per file uploaded or unchanged, and the archived models.");
            s.Response(400, "No files, a file that is no model or lies outside the folder, or a model the service refuses.");
            s.Response(404, "Not in local mode.");
            s.Response(409, "A model belongs to another owner.");
            s.Response(413, "A model has more than 1 GB.");
            s.Response(502, "A model could not be uploaded or archived; upload again.");
            s.Response(503, "The Guideline or Ontology Service is unavailable.");
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        if (!apps.Value.IsLocalMode(environment))
        {
            await Send.NotFoundAsync(ct);
            return;
        }

        var packageId = Route<string>("packageId")!;
        var operationId = $"local-{Guid.NewGuid():N}";
        try
        {
            if (packageId.Length > 200)
                throw new AppRegistrationException(StatusCodes.Status400BadRequest, "The package id has more than 200 characters.");
            using var form = await ModelForm.ReadAsync(HttpContext.Request, store, PathOf, ct);
            if (form.Files.Count == 0)
                throw new AppRegistrationException(StatusCodes.Status400BadRequest,
                    "No models: send each file of the package's folder gaeco/ as a field of the form.");
            var before = repository.GetModelInfos()
                .Where(m => m.PackageId == packageId)
                .Select(m => (m.Path, m.Archived, m.UploadedHash))
                .ToList();
            var files = await models.CheckAsync(packageId, operationId, form.Files, ct);
            models.Keep(operationId, files);
            var failed = await models.CommitAsync(packageId, operationId, ct);
            // The files are the package's models now; the prepared files are not needed.
            models.Abort(packageId, operationId);
            if (failed.Count > 0)
            {
                foreach (var error in failed)
                    AddError(error);
                await Send.ErrorsAsync(StatusCodes.Status502BadGateway, ct);
                return;
            }

            var declared = files.Select(f => f.Path).ToHashSet(StringComparer.Ordinal);
            await Send.OkAsync(new PutLocalModelsResponse
            {
                PackageId = packageId,
                Files =
                [
                    .. files.Select(f => new LocalModelFile(f.Path, f.Kind.ToString(),
                        before.Any(m => m.Path == f.Path && !m.Archived && m.UploadedHash == f.Hash) ? "unchanged" : "uploaded")),
                ],
                Archived = [.. before.Where(m => !m.Archived && !declared.Contains(m.Path)).Select(m => m.Path)],
            }, ct);
        }
        catch (AppRegistrationException ex)
        {
            foreach (var error in ex.Errors)
                AddError(error);
            await Send.ErrorsAsync(ex.StatusCode, ct);
        }
        catch (BadHttpRequestException ex)
        {
            // Kestrel: the body exceeds the limit (413) or ended early.
            AddError(ex.Message);
            await Send.ErrorsAsync(ex.StatusCode, ct);
        }
        finally
        {
            models.CollectGarbage();
        }
    }

    /// <summary>The field name when it is a model path, else the file name without folders; every section is a file.</summary>
    private static string PathOf(string name, string? fileName)
    {
        if (AppModelService.KindOf(name) is not null)
            return name;
        fileName ??= string.Empty;
        var path = fileName[(fileName.LastIndexOfAny(['/', '\\']) + 1)..];
        return path.Length > 0 ? path
            : throw new AppRegistrationException(StatusCodes.Status400BadRequest,
                $"The field '{name}' names no model: use its path below gaeco/ as field name, or send a file.");
    }
}
