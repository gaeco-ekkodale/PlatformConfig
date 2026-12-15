// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;
using Gaeco.PlatformConfig.Api.Services.Apps;
using Gaeco.PlatformConfig.Api.Services.Models;

namespace Gaeco.PlatformConfig.Api.Endpoints.Apps;

/// <summary>
/// The models of a <c>multipart/form-data</c> request, streamed section by section into the
/// <see cref="ModelFileStore"/>; the lease keeps them until the request is done.
/// </summary>
public sealed class ModelForm : IDisposable
{
    /// <summary>The largest request: several models of up to <see cref="ModelFileStore.MaxFileBytes"/>.</summary>
    public const long MaxRequestBytes = 4L << 30;

    /// <summary>The largest text field, e.g. the JSON of a prepare.</summary>
    private const int MaxFieldBytes = 1 << 20;

    private ModelForm(ModelLease lease) => Lease = lease;

    public ModelLease Lease { get; }

    /// <summary>The model files by their path relative to the package's model folder.</summary>
    public Dictionary<string, StoredModel> Files { get; } = new(StringComparer.Ordinal);

    /// <summary>The text fields by name.</summary>
    public Dictionary<string, string> Fields { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Reads the form. A section whose <paramref name="pathOf"/> is null is a text field; any other goes to the store
    /// under that path. A path that is no model is refused without storing its content.
    /// </summary>
    /// <param name="pathOf">Per section its field name and file name (null without one): its path, or null.</param>
    /// <exception cref="AppRegistrationException">400 for a malformed form, a path twice or a path that is no model;
    /// 413 for a model larger than <see cref="ModelFileStore.MaxFileBytes"/>.</exception>
    public static async Task<ModelForm> ReadAsync(
        HttpRequest request, ModelFileStore store, Func<string, string?, string?> pathOf, CancellationToken ct)
    {
        if (!MediaTypeHeaderValue.TryParse(request.ContentType, out var type)
            || !type.MediaType.Equals("multipart/form-data", StringComparison.OrdinalIgnoreCase)
            || HeaderUtilities.RemoveQuotes(type.Boundary).Value is not { Length: > 0 } boundary)
            throw new AppRegistrationException(StatusCodes.Status400BadRequest, "Send the models as multipart/form-data.");

        var form = new ModelForm(store.Lease());
        try
        {
            var errors = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var reader = new MultipartReader(boundary, request.Body);
            while (await ReadNextAsync(reader, ct) is { } section)
            {
                ContentDispositionHeaderValue.TryParse(section.ContentDisposition, out var disposition);
                var name = HeaderUtilities.RemoveQuotes(disposition?.Name ?? default).Value ?? string.Empty;
                var fileName = disposition is null ? null
                    : HeaderUtilities.RemoveQuotes(disposition.FileNameStar.HasValue ? disposition.FileNameStar : disposition.FileName).Value;
                var path = pathOf(name, string.IsNullOrEmpty(fileName) ? null : fileName)?.Replace('\\', '/').Trim();

                if (path is null)
                    form.Fields[name] = await ReadFieldAsync(name, section.Body, ct);
                else if (!seen.Add(path))
                    errors.Add($"{path}: sent twice.");
                else if (AppModelService.PathError(path) is { } error)
                    errors.Add(error);
                else
                    form.Files[path] = await SaveAsync(store, section.Body, form.Lease, path, ct);
            }
            if (errors.Count > 0)
                throw new AppRegistrationException(StatusCodes.Status400BadRequest, errors);
            return form;
        }
        catch
        {
            form.Dispose();
            throw;
        }
    }

    public void Dispose() => Lease.Dispose();

    private static async Task<MultipartSection?> ReadNextAsync(MultipartReader reader, CancellationToken ct)
    {
        try
        {
            return await reader.ReadNextSectionAsync(ct);
        }
        catch (InvalidDataException ex)
        {
            throw new AppRegistrationException(StatusCodes.Status400BadRequest, $"The form is malformed: {ex.Message}");
        }
    }

    private static async Task<StoredModel> SaveAsync(ModelFileStore store, Stream body, ModelLease lease, string path, CancellationToken ct)
    {
        try
        {
            return await store.SaveAsync(body, lease, ct);
        }
        catch (ModelTooLargeException ex)
        {
            throw new AppRegistrationException(StatusCodes.Status413PayloadTooLarge, $"{path}: {ex.Message}");
        }
        catch (InvalidDataException ex)
        {
            throw new AppRegistrationException(StatusCodes.Status400BadRequest, $"The form is malformed: {ex.Message}");
        }
    }

    private static async Task<string> ReadFieldAsync(string name, Stream body, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[16384];
        int read;
        while ((read = await body.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > MaxFieldBytes)
                throw new AppRegistrationException(StatusCodes.Status400BadRequest,
                    $"The field '{name}' has more than {MaxFieldBytes >> 20} MB.");
            buffer.Write(chunk, 0, read);
        }
        return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
    }
}
