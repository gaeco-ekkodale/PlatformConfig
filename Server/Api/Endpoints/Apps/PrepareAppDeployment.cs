// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Text.Json;
using FastEndpoints;
using Gaeco.PlatformConfig.Api.Core.Extensions;
using Gaeco.PlatformConfig.Api.Services.Apps;
using Gaeco.PlatformConfig.Api.Services.Interfaces.Apps;
using Gaeco.PlatformConfig.Api.Services.Models;

namespace Gaeco.PlatformConfig.Api.Endpoints.Apps;

/// <summary>The form field <c>request</c> of a prepare.</summary>
public class PrepareAppDeploymentRequest
{
    /// <summary>The name of the stack.</summary>
    public string Stack { get; set; } = string.Empty;

    /// <summary>Per service of the stack its <c>app.*</c> labels.</summary>
    public Dictionary<string, Dictionary<string, string?>> Services { get; set; } = [];
}

public class PrepareAppDeploymentResponse
{
    /// <summary>Per service the environment variables to set; empty, the services bring their client id and secret.</summary>
    public Dictionary<string, Dictionary<string, string>> Services { get; set; } = [];
}

/// <summary>
/// Prepare of a deployment: checks the models of the package, adds the clients, roles and Kafka rights the labels
/// declare, each backend's client with the secret of its label <c>app.client.secret</c>.
/// </summary>
public class PrepareAppDeployment(IAppRegistrationService registrations, IAppModelService models, ModelFileStore store)
    : EndpointWithoutRequest<PrepareAppDeploymentResponse>
{
    /// <summary>The form field with the JSON of <see cref="PrepareAppDeploymentRequest"/>.</summary>
    public const string RequestField = "request";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public override void Configure()
    {
        Put("apps/{packageId}/deployments/{operationId}");
        AuthSchemes(PlatformKeyAuthentication.Scheme);
        Policies(PlatformKeyAuthentication.Policy);
        AllowFileUploads(dontAutoBindFormData: true);
        MaxRequestBodySize(ModelForm.MaxRequestBytes);
        Summary(s =>
        {
            s.Summary = "Prepares the deployment of a package (AppOrchestrator).";
            s.Description = "multipart/form-data: the field request (without file name) holds the JSON { stack, services: per service its app.* labels }; each file of the package's folder gaeco/ is a field with a file name, its field name the path below that folder, percent-encoded. Creates what the app.* labels of the services declare and is missing: the Keycloak clients of the ids in app.client (core-<slug> or app-<slug>), which it claims for the package, their service accounts, the scope kafka, roles, Kafka rights and inboxes. Every client with a backend service needs app.client.secret on its backend services: its client gets that secret, created with it or set on it; the value is not stored. Checks the models with the Guideline and Ontology Service, the package id as owner; a model that cannot be uploaded or belongs to another owner fails the prepare before anything is added. Removes nothing. Idempotent per operation id; other labels under the same operation id add what they need, and commit applies the labels and files of the last prepare. At most 1 GB per model. Requires the header X-Platform-Key with the registration key.";
            s.Response<PrepareAppDeploymentResponse>(200, "Prepared; services is empty, the services bring their client id and secret.");
            s.Response(400, "The form, the labels or the models are invalid; the deployment must not start.");
            s.Response(409, "The operation id, a name or a model belongs to another package or the platform, or the operation is no longer prepared.");
            s.Response(413, "A model has more than 1 GB.");
            s.Response(503, "Keycloak, Kafka, the Guideline or the Ontology Service is unavailable; prepare again or abort.");
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var packageId = Route<string>("packageId")!;
        var operationId = Route<string>("operationId")!;
        try
        {
            if (operationId.Length > 200 || packageId.Length > 200)
                throw new AppRegistrationException(StatusCodes.Status400BadRequest,
                    "The package id and the operation id have at most 200 characters.");

            using var form = await ModelForm.ReadAsync(HttpContext.Request, store,
                (name, fileName) => fileName is null ? null : Uri.UnescapeDataString(name), ct);
            var request = Parse(form.Fields.GetValueOrDefault(RequestField));
            var files = await models.CheckAsync(packageId, operationId, form.Files, ct);
            var services = await registrations.PrepareAsync(packageId, operationId, request.Stack, request.Services);
            models.Keep(operationId, files);
            await Send.OkAsync(new PrepareAppDeploymentResponse { Services = services }, ct);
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
            // What a failed prepare stored, and the files of the prepare this one replaced.
            models.CollectGarbage();
        }
    }

    private static PrepareAppDeploymentRequest Parse(string? json)
    {
        PrepareAppDeploymentRequest? request = null;
        try
        {
            if (json is not null)
                request = JsonSerializer.Deserialize<PrepareAppDeploymentRequest>(json, Json);
        }
        catch (JsonException ex)
        {
            throw new AppRegistrationException(StatusCodes.Status400BadRequest, $"The field {RequestField} is no valid JSON: {ex.Message}");
        }
        if (request is null)
            throw new AppRegistrationException(StatusCodes.Status400BadRequest,
                $"The field {RequestField} with the JSON of stack and services is missing.");
        if (string.IsNullOrWhiteSpace(request.Stack))
            throw new AppRegistrationException(StatusCodes.Status400BadRequest, "Stack is required.");
        request.Services ??= [];
        return request;
    }
}
