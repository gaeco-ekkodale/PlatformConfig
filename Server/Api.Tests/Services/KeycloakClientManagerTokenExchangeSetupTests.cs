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
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using Gaeco.PlatformConfig.Api.Core.Options;
using Gaeco.PlatformConfig.Api.Services.Interfaces.Keycloak;
using Gaeco.PlatformConfig.Api.Services.Keycloak;

namespace Gaeco.PlatformConfig.Api.Tests.Services;

/// <summary>
/// Keycloak exchanges a token only when the subject token names the PluginHost's client in <c>aud</c>. Every user
/// token of the shell gets it from an audience mapper; the scope app-roles brings the apps the user holds roles of.
/// </summary>
public class KeycloakClientManagerTokenExchangeSetupTests
{
    private const string Admin = "http://keycloak.test/admin/realms/gaeco";

    /// <summary>The admin API of the shell's client (sh), the PluginHost's client (ph) and the client scopes.</summary>
    private sealed class FakeKeycloak : HttpMessageHandler
    {
        public bool ShellExists { get; init; } = true;
        public JsonArray Scopes { get; } = [];
        public JsonArray ShellMappers { get; } = [];
        public Dictionary<string, JsonArray> DefaultScopes { get; } = new() { ["sh"] = [], ["ph"] = [] };
        public List<string> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.ToString().Replace(Admin, "");
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            Requests.Add($"{request.Method} {path}");

            switch (request.Method.Method, path)
            {
                case ("GET", "/clients?clientId=core-plugin-host-client"):
                    return Json(ShellExists ? JsonNode.Parse("""[{"id":"sh","clientId":"core-plugin-host-client"}]""")! : new JsonArray());
                case ("GET", "/clients?clientId=pluginhost"):
                    return Json(JsonNode.Parse("""[{"id":"ph","clientId":"pluginhost"}]""")!);
                case ("GET", "/clients/sh/protocol-mappers/models"):
                    return Json(ShellMappers.DeepClone());
                case ("POST", "/clients/sh/protocol-mappers/models"):
                    ShellMappers.Add(JsonNode.Parse(body!));
                    return new HttpResponseMessage(HttpStatusCode.Created);
                case ("GET", "/client-scopes"):
                    return Json(Scopes.DeepClone());
                case ("POST", "/client-scopes"):
                    var scope = JsonNode.Parse(body!)!.AsObject();
                    scope["id"] = "roles";
                    Scopes.Add(scope);
                    return new HttpResponseMessage(HttpStatusCode.Created);
                case ("GET", var p) when p.EndsWith("/default-client-scopes", StringComparison.Ordinal):
                    return Json(DefaultScopes[p.Split('/')[2]].DeepClone());
                case ("PUT", var p) when p.EndsWith("/default-client-scopes/roles", StringComparison.Ordinal):
                    DefaultScopes[p.Split('/')[2]].Add(new JsonObject { ["id"] = "roles", ["name"] = KeycloakAppClient.AppRolesScope });
                    return new HttpResponseMessage(HttpStatusCode.NoContent);
                default:
                    return new HttpResponseMessage(HttpStatusCode.NotFound);
            }
        }

        private static HttpResponseMessage Json(JsonNode body) =>
            new(HttpStatusCode.OK) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
    }

    private static KeycloakClientManager CreateSut(FakeKeycloak keycloak)
    {
        var httpClientFactory = Substitute.For<IHttpClientFactory>();
        httpClientFactory.CreateClient("KeycloakClient").Returns(_ => new HttpClient(keycloak, disposeHandler: false));
        return new KeycloakClientManager(
            Options.Create(new KeycloakOptions { Host = "http://keycloak.test", Realm = "gaeco", ClientId = "platformconfig", ClientSecret = "secret", PluginHostClientId = "pluginhost" }),
            httpClientFactory,
            Substitute.For<ILogger<KeycloakClientManager>>(),
            Substitute.For<IKeycloakHelper>());
    }

    [Fact]
    public async Task EnsureTokenExchange_AddsTheAudienceOfThePluginHost_AndTheScopeAppRolesToBothClients_Once()
    {
        var keycloak = new FakeKeycloak();
        var sut = CreateSut(keycloak);

        await sut.EnsureTokenExchange();
        await sut.EnsureTokenExchange();

        var mapper = Assert.Single(keycloak.ShellMappers)!;
        Assert.Equal("oidc-audience-mapper", mapper["protocolMapper"]!.GetValue<string>());
        Assert.Equal("pluginhost", mapper["config"]!["included.client.audience"]!.GetValue<string>());
        Assert.Equal("true", mapper["config"]!["access.token.claim"]!.GetValue<string>());
        Assert.Equal(KeycloakAppClient.AppRolesScope, Assert.Single(keycloak.Scopes)!["name"]!.GetValue<string>());
        Assert.Single(keycloak.DefaultScopes["sh"]);
        Assert.Single(keycloak.DefaultScopes["ph"]);
    }

    /// <summary>The realm export has everything already: nothing is written.</summary>
    [Fact]
    public async Task EnsureTokenExchange_WritesNothing_WhenTheRealmHasItAll()
    {
        var keycloak = new FakeKeycloak();
        keycloak.ShellMappers.Add(JsonNode.Parse("""
            {"id":"m1","protocolMapper":"oidc-audience-mapper","config":{"included.client.audience":"pluginhost"}}
            """));
        keycloak.Scopes.Add(new JsonObject { ["id"] = "roles", ["name"] = KeycloakAppClient.AppRolesScope });
        foreach (var scopes in keycloak.DefaultScopes.Values)
            scopes.Add(new JsonObject { ["id"] = "roles", ["name"] = KeycloakAppClient.AppRolesScope });

        await CreateSut(keycloak).EnsureTokenExchange();

        Assert.DoesNotContain(keycloak.Requests, r => r.StartsWith("POST ") || r.StartsWith("PUT "));
    }

    [Fact]
    public async Task EnsureTokenExchange_WritesNothing_WithoutTheShellsClient()
    {
        var keycloak = new FakeKeycloak { ShellExists = false };

        await CreateSut(keycloak).EnsureTokenExchange();

        Assert.DoesNotContain(keycloak.Requests, r => r.StartsWith("POST ") || r.StartsWith("PUT "));
    }
}
