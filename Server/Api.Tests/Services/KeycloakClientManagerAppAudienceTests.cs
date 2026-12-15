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
/// The app servers check that a token names them in <c>aud</c>. A plugin token names the plugin's client and the
/// servers the plugin declares; these come from the client scope app-audiences: one audience mapper per app client
/// with a backend, an optional scope of the PluginHost's client, which the token exchange asks for together with them.
/// </summary>
public class KeycloakClientManagerAppAudienceTests
{
    private const string Admin = "http://keycloak.test/admin/realms/gaeco";
    private const string TokenUrl = "http://keycloak.test/realms/gaeco/protocol/openid-connect/token";

    /// <summary>The admin API of the scopes and the token endpoint.</summary>
    private sealed class FakeKeycloak : HttpMessageHandler
    {
        public JsonArray Scopes { get; } = [];
        public JsonArray OptionalScopes { get; } = [];
        public List<string> Requests { get; } = [];
        public List<List<KeyValuePair<string, string>>> Exchanges { get; } = [];

        /// <summary>The answers of the token endpoint, one per exchange.</summary>
        public Queue<Func<HttpResponseMessage>> TokenAnswers { get; } = [];

        private int _mappers;

        public JsonArray Mappers(string scopeId) =>
            Scopes.Single(s => s!["id"]!.GetValue<string>() == scopeId)!["protocolMappers"]!.AsArray();

        public void AddScope(string id, string name, params string[] audiences)
        {
            var mappers = new JsonArray();
            foreach (var audience in audiences)
                mappers.Add(Mapper(audience));
            Scopes.Add(new JsonObject { ["id"] = id, ["name"] = name, ["protocolMappers"] = mappers });
        }

        private JsonObject Mapper(string audience) => new()
        {
            ["id"] = $"m{++_mappers}",
            ["name"] = $"audience {audience}",
            ["protocolMapper"] = "oidc-audience-mapper",
            ["config"] = new JsonObject { ["included.client.audience"] = audience },
        };

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var url = request.RequestUri!.ToString();
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            Requests.Add($"{request.Method} {url.Replace(Admin, "")}");

            if (request.Method == HttpMethod.Post && url == TokenUrl)
            {
                Exchanges.Add(Form(body!));
                return TokenAnswers.Dequeue()();
            }

            const string mappersPath = "/protocol-mappers/models";
            switch (request.Method.Method, url.Replace(Admin, ""))
            {
                case ("GET", "/client-scopes"):
                    return Json(Scopes.DeepClone());
                case ("POST", "/client-scopes"):
                    var scope = JsonNode.Parse(body!)!.AsObject();
                    scope["id"] = "aud";
                    scope["protocolMappers"] = new JsonArray();
                    Scopes.Add(scope);
                    return new HttpResponseMessage(HttpStatusCode.Created);
                case ("GET", "/clients?clientId=pluginhost"):
                    return Json(JsonNode.Parse("""[{"id":"ph","clientId":"pluginhost"}]""")!);
                case ("GET", "/clients/ph/optional-client-scopes"):
                    return Json(OptionalScopes.DeepClone());
                case ("PUT", "/clients/ph/optional-client-scopes/aud"):
                    OptionalScopes.Add(new JsonObject { ["id"] = "aud", ["name"] = KeycloakAppClient.AppAudiencesScope });
                    return new HttpResponseMessage(HttpStatusCode.NoContent);
                case ("GET", "/client-scopes/aud" + mappersPath):
                    return Json(Mappers("aud").DeepClone());
                case ("POST", "/client-scopes/aud" + mappersPath):
                    var config = JsonNode.Parse(body!)!["config"]!;
                    Mappers("aud").Add(Mapper(config["included.client.audience"]!.GetValue<string>()));
                    return new HttpResponseMessage(HttpStatusCode.Created);
                case ("DELETE", var path) when path.StartsWith("/client-scopes/aud" + mappersPath + "/", StringComparison.Ordinal):
                    var id = path[(path.LastIndexOf('/') + 1)..];
                    var mappers = Mappers("aud");
                    mappers.Remove(mappers.Single(m => m!["id"]!.GetValue<string>() == id));
                    return new HttpResponseMessage(HttpStatusCode.NoContent);
                default:
                    return new HttpResponseMessage(HttpStatusCode.NotFound);
            }
        }

        private static List<KeyValuePair<string, string>> Form(string body) =>
        [
            .. body.Split('&').Select(pair => pair.Split('=')).Select(pair => new KeyValuePair<string, string>(
                Uri.UnescapeDataString(pair[0].Replace('+', ' ')), Uri.UnescapeDataString(pair[1].Replace('+', ' ')))),
        ];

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

    private static HttpResponseMessage Token() => new(HttpStatusCode.OK)
    {
        Content = new StringContent("""{"access_token":"plugin-token","expires_in":300,"refresh_expires_in":0,"token_type":"Bearer","session_state":"s","scope":"profile"}""",
            Encoding.UTF8, "application/json"),
    };

    private static HttpResponseMessage Error(string error, string description) => new(HttpStatusCode.BadRequest)
    {
        Content = new StringContent($$"""{"error":"{{error}}","error_description":"{{description}}"}""", Encoding.UTF8, "application/json"),
    };

    private static List<string> Values(List<KeyValuePair<string, string>> form, string key) =>
        [.. form.Where(p => p.Key == key).Select(p => p.Value)];

    [Fact]
    public async Task AddAppAudience_CreatesTheScope_MakesItOptionalForThePluginHost_AndAddsEachAudienceOnce()
    {
        var keycloak = new FakeKeycloak();
        var sut = CreateSut(keycloak);

        await sut.AddAppAudience("core-guideline");
        await sut.AddAppAudience("core-guideline");
        await sut.AddAppAudience("core-instance");

        var scope = Assert.Single(keycloak.Scopes)!;
        Assert.Equal(KeycloakAppClient.AppAudiencesScope, scope["name"]!.GetValue<string>());
        Assert.Equal("false", scope["attributes"]!["include.in.token.scope"]!.GetValue<string>());
        Assert.Equal(["core-guideline", "core-instance"],
            keycloak.Mappers("aud").Select(m => m!["config"]!["included.client.audience"]!.GetValue<string>()));
        Assert.Single(keycloak.OptionalScopes);
        Assert.Single(keycloak.Requests, r => r == "PUT /clients/ph/optional-client-scopes/aud");
    }

    /// <summary>The scope from the realm export is used as it is; the PluginHost's client gets it when it lacks it.</summary>
    [Fact]
    public async Task AddAppAudience_UsesTheScopeOfTheRealm()
    {
        var keycloak = new FakeKeycloak();
        keycloak.AddScope("aud", KeycloakAppClient.AppAudiencesScope, "core-access");
        keycloak.OptionalScopes.Add(new JsonObject { ["id"] = "aud", ["name"] = KeycloakAppClient.AppAudiencesScope });

        await CreateSut(keycloak).AddAppAudience("core-access");

        Assert.DoesNotContain(keycloak.Requests, r => r.StartsWith("POST ") || r.StartsWith("PUT "));
    }

    [Fact]
    public async Task RemoveAppAudience_RemovesOnlyThatClientsMapper_AndIsNoErrorWithoutTheScope()
    {
        await CreateSut(new FakeKeycloak()).RemoveAppAudience("core-guideline");

        var keycloak = new FakeKeycloak();
        keycloak.AddScope("aud", KeycloakAppClient.AppAudiencesScope, "core-guideline", "core-instance");
        await CreateSut(keycloak).RemoveAppAudience("core-guideline");

        Assert.Equal(["core-instance"],
            keycloak.Mappers("aud").Select(m => m!["config"]!["included.client.audience"]!.GetValue<string>()));
    }
}
