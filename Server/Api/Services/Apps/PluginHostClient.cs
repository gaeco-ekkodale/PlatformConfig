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
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using Gaeco.PlatformConfig.Api.Core.Options;
using Gaeco.PlatformConfig.Api.Services.Keycloak;
using Gaeco.PlatformConfig.Api.Services.Models;

namespace Gaeco.PlatformConfig.Api.Services.Apps;

/// <summary>The PluginHost refused the MFE list or did not answer.</summary>
public class PluginHostException(string message, HttpStatusCode? status = null, Exception? inner = null)
    : Exception(message, inner)
{
    /// <summary>The status the PluginHost answered with; null when it did not answer.</summary>
    public HttpStatusCode? Status { get; } = status;
}

/// <summary>
/// The PluginHost of the environment. It gets the MFE containers and the labels of the containers of the
/// AppOrchestrator's snapshot (<c>PUT /api/plugins</c>) and, per client, the app servers its plugin tokens name in
/// <c>aud</c>.
/// </summary>
public interface IPluginHostClient
{
    /// <param name="plugins">The MFE containers as the AppOrchestrator reported them.</param>
    /// <param name="containers">The containers with <c>app.*</c> labels as the AppOrchestrator reported them.</param>
    /// <param name="audiences">Per client id the client ids of the app servers its plugins call.</param>
    Task PutPluginsAsync(
        JsonArray plugins, JsonArray containers, IReadOnlyDictionary<string, List<string>> audiences, CancellationToken ct);
}

/// <inheritdoc />
public sealed class PluginHostClient(
    IHttpClientFactory httpClientFactory, IOptions<PluginHostOptions> options) : IPluginHostClient
{
    public const string HttpClientName = "PluginHost";

    /// <inheritdoc />
    public async Task PutPluginsAsync(
        JsonArray plugins, JsonArray containers, IReadOnlyDictionary<string, List<string>> audiences, CancellationToken ct)
    {
        var body = new JsonObject
        {
            ["plugins"] = plugins.DeepClone(),
            ["containers"] = containers.DeepClone(),
            ["audiences"] = new JsonObject(audiences
                .OrderBy(a => a.Key, StringComparer.Ordinal)
                .Select(a => KeyValuePair.Create<string, JsonNode?>(a.Key, new JsonArray([.. a.Value.Select(v => JsonValue.Create(v))])))),
        };
        using var request = new HttpRequestMessage(HttpMethod.Put, options.Value.Url.TrimEnd('/') + "/api/plugins")
        {
            Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
        };

        HttpResponseMessage response;
        try
        {
            response = await httpClientFactory.CreateClient(HttpClientName).SendAsync(request, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or KeycloakException
                                       || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            throw new PluginHostException($"The PluginHost is unreachable: {ex.Message}", inner: ex);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
                throw new PluginHostException(
                    $"The PluginHost refused the MFE list ({(int)response.StatusCode}): " +
                    ModelServiceClient.ErrorText(await response.Content.ReadAsStringAsync(ct)),
                    response.StatusCode);
        }
    }
}
