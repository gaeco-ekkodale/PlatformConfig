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
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Gaeco.PlatformConfig.Api.Core.Options;
using Gaeco.PlatformConfig.Api.Services.Keycloak;
using Gaeco.PlatformConfig.Domain.Models;

namespace Gaeco.PlatformConfig.Api.Services.Models;

/// <summary>What a check of a model file found.</summary>
/// <param name="Problems">Why the file cannot be uploaded; empty when it can.</param>
/// <param name="OwnerConflict">The model belongs to another owner.</param>
/// <param name="Identifier">The ontology IRI or the guideline identifier the file declares, if any.</param>
public sealed record ModelCheck(IReadOnlyList<string> Problems, bool OwnerConflict, string? Identifier);

/// <summary>A model as its service lists it.</summary>
/// <param name="Id">Its id in the service.</param>
/// <param name="Name">Its name.</param>
/// <param name="Identifier">The ontology IRI; null for a guideline.</param>
/// <param name="Owner">Its owner: a package id or <c>admin</c>.</param>
/// <param name="ArchivedFrom">The package it was archived from, if any.</param>
public sealed record ServiceModel(Guid Id, string Name, string? Identifier, string? Owner, string? ArchivedFrom);

/// <summary>A call to the Guideline or Ontology Service that failed.</summary>
public class ModelServiceException(string message, HttpStatusCode? status = null, Exception? inner = null)
    : Exception(message, inner)
{
    /// <summary>The status the service answered with; null when it did not answer.</summary>
    public HttpStatusCode? Status { get; } = status;
}

/// <summary>
/// The Guideline and the Ontology Service, called with the server's service account (<see cref="ServiceAccountHandler"/>
/// on the HttpClient). Every call that changes or checks a model names its owner in the form field <c>owner</c>.
/// </summary>
public interface IModelServiceClient
{
    /// <summary>Checks a file as an upload would; nothing is stored.</summary>
    /// <param name="content">The content, streamed to the service; seekable, so a refused request can go again.</param>
    /// <param name="replaces">The ontology the file replaces, if known.</param>
    Task<ModelCheck> CheckAsync(AppModelKind kind, string fileName, Stream content, string owner, Guid? replaces, CancellationToken ct);

    /// <summary>
    /// Uploads a file; the service replaces the model of its identifier (guideline) or IRI (ontology), and keeps
    /// unchanged content as it is.
    /// </summary>
    /// <param name="content">The content, streamed to the service; seekable, so a refused request can go again.</param>
    /// <returns>The id of the model in its service.</returns>
    Task<Guid> UploadAsync(AppModelKind kind, string fileName, Stream content, string owner, CancellationToken ct);

    /// <summary>Hands the model to the admin; it stays published. A model that is gone is no error.</summary>
    Task ArchiveAsync(AppModelKind kind, Guid id, CancellationToken ct);

    /// <summary>All models of the kind.</summary>
    Task<List<ServiceModel>> ListAsync(AppModelKind kind, CancellationToken ct);
}

/// <inheritdoc />
public sealed class ModelServiceClient(
    IHttpClientFactory httpClientFactory, IOptions<ModelsOptions> options) : IModelServiceClient
{
    public const string HttpClientName = "ModelServices";

    /// <summary>A check or upload of a model of 1 GB takes the service minutes.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromMinutes(30);

    /// <inheritdoc />
    public async Task<ModelCheck> CheckAsync(
        AppModelKind kind, string fileName, Stream content, string owner, Guid? replaces, CancellationToken ct)
    {
        var path = kind == AppModelKind.Ontology
            ? "/Ontology/check" + (replaces is { } id ? $"?replaces={id}" : string.Empty)
            : "/guideline/check";
        using var response = await SendAsync(kind, HttpMethod.Post, path, Form(fileName, content, owner), ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (response.StatusCode == HttpStatusCode.Conflict)
            return new ModelCheck([ErrorText(body)], OwnerConflict: true, Identifier: null);
        if (!response.IsSuccessStatusCode)
            throw Failure(kind, "check", response.StatusCode, body);

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        var problems = new List<string>();
        var ownerConflict = false;
        if (root.TryGetProperty("issues", out var issues) && issues.ValueKind == JsonValueKind.Array)
        {
            foreach (var issue in issues.EnumerateArray())
            {
                var code = Text(issue, "code");
                ownerConflict |= code is not null && code.Contains("Owner", StringComparison.OrdinalIgnoreCase);
                var classification = Text(issue, "classification");
                problems.Add((Text(issue, "message") ?? code ?? "invalid")
                    + (classification is null ? string.Empty : $" ({classification})"));
            }
        }
        var identifier = kind == AppModelKind.Ontology ? Text(root, "iri") : Text(root, "guidelineId");
        return new ModelCheck(problems, ownerConflict, identifier);
    }

    /// <inheritdoc />
    public async Task<Guid> UploadAsync(
        AppModelKind kind, string fileName, Stream content, string owner, CancellationToken ct)
    {
        var path = kind == AppModelKind.Ontology ? "/Ontology" : "/guideline";
        using var response = await SendAsync(kind, HttpMethod.Post, path, Form(fileName, content, owner), ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
            throw Failure(kind, "upload", response.StatusCode, body);

        using var document = JsonDocument.Parse(body);
        return document.RootElement.TryGetProperty("id", out var value) && value.TryGetGuid(out var uploaded)
            ? uploaded
            : throw new ModelServiceException($"The {Name(kind)} Service answered the upload of {fileName} without an id.");
    }

    /// <inheritdoc />
    public async Task ArchiveAsync(AppModelKind kind, Guid id, CancellationToken ct)
    {
        var path = kind == AppModelKind.Ontology ? $"/Ontology/{id}/archive" : $"/guideline/{id}/archive";
        using var response = await SendAsync(kind, HttpMethod.Post, path, null, ct);
        if (!response.IsSuccessStatusCode && response.StatusCode != HttpStatusCode.NotFound)
            throw Failure(kind, "archive", response.StatusCode, await response.Content.ReadAsStringAsync(ct));
    }

    /// <inheritdoc />
    public async Task<List<ServiceModel>> ListAsync(AppModelKind kind, CancellationToken ct)
    {
        using var response = await SendAsync(
            kind, HttpMethod.Get, kind == AppModelKind.Ontology ? "/ontologies" : "/guidelines", null, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
            throw Failure(kind, "list", response.StatusCode, body);

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        var items = root.ValueKind == JsonValueKind.Array
            ? root
            : root.ValueKind == JsonValueKind.Object && root.TryGetProperty("items", out var paged) ? paged : default;
        if (items.ValueKind != JsonValueKind.Array)
            return [];
        return
        [
            .. items.EnumerateArray()
                .Where(item => item.ValueKind == JsonValueKind.Object
                    && item.TryGetProperty("id", out var id) && id.TryGetGuid(out _))
                .Select(item => new ServiceModel(
                    item.GetProperty("id").GetGuid(),
                    Text(item, "name") ?? string.Empty,
                    Text(item, "iri"),
                    Text(item, "owner"),
                    Text(item, "archivedFrom"))),
        ];
    }

    private async Task<HttpResponseMessage> SendAsync(
        AppModelKind kind, HttpMethod method, string path, HttpContent? content, CancellationToken ct)
    {
        var baseUrl = kind == AppModelKind.Ontology ? options.Value.OntologyUrl : options.Value.GuidelineUrl;
        using var request = new HttpRequestMessage(method, baseUrl.TrimEnd('/') + path) { Content = content };
        try
        {
            return await httpClientFactory.CreateClient(HttpClientName).SendAsync(request, ct);
        }
        catch (HttpRequestException ex)
        {
            throw new ModelServiceException($"The {Name(kind)} Service is unreachable: {ex.Message}", inner: ex);
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new ModelServiceException($"The {Name(kind)} Service did not answer in time.", inner: ex);
        }
        catch (KeycloakException ex)
        {
            throw new ModelServiceException(ex.Message, inner: ex);
        }
    }

    private static MultipartFormDataContent Form(string fileName, Stream content, string owner)
    {
        var file = new StreamContent(content, 81920);
        file.Headers.ContentType = new MediaTypeHeaderValue(
            fileName.EndsWith(".ttl", StringComparison.OrdinalIgnoreCase) ? "text/turtle" : "application/json");
        return new MultipartFormDataContent
        {
            { file, "file", Path.GetFileName(fileName) },
            { new StringContent(owner), "owner" },
        };
    }

    private static ModelServiceException Failure(AppModelKind kind, string action, HttpStatusCode status, string body) =>
        new($"The {Name(kind)} Service refused the {action} ({(int)status}): {ErrorText(body)}", status);

    private static string Name(AppModelKind kind) => kind == AppModelKind.Ontology ? "Ontology" : "Guideline";

    /// <summary>A readable line from an error body: its issues, errors, detail or title, else the body.</summary>
    internal static string ErrorText(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return "(no details)";
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return body.Trim();

            var messages = new List<string>();
            if (root.TryGetProperty("issues", out var issues) && issues.ValueKind == JsonValueKind.Array)
                messages.AddRange(issues.EnumerateArray().Select(issue => Text(issue, "message")).OfType<string>());
            if (root.TryGetProperty("errors", out var errors))
            {
                if (errors.ValueKind == JsonValueKind.Object)
                    messages.AddRange(errors.EnumerateObject()
                        .Where(error => error.Value.ValueKind == JsonValueKind.Array)
                        .SelectMany(error => error.Value.EnumerateArray())
                        .Where(value => value.ValueKind == JsonValueKind.String)
                        .Select(value => value.GetString()!));
                else if (errors.ValueKind == JsonValueKind.Array)
                    messages.AddRange(errors.EnumerateArray()
                        .Select(error => error.ValueKind == JsonValueKind.String
                            ? error.GetString()
                            : Text(error, "reason") ?? Text(error, "message"))
                        .OfType<string>());
            }
            if (messages.Count == 0 && (Text(root, "detail") ?? Text(root, "error") ?? Text(root, "title")) is { } line)
                messages.Add(line);
            return messages.Count > 0 ? string.Join(" ", messages.Distinct()) : body.Trim();
        }
        catch (JsonException)
        {
            return body.Trim();
        }
    }

    private static string? Text(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value)
            ? value.ValueKind switch
            {
                JsonValueKind.String => value.GetString(),
                JsonValueKind.Null or JsonValueKind.Undefined => null,
                _ => value.ToString(),
            }
            : null;
}
