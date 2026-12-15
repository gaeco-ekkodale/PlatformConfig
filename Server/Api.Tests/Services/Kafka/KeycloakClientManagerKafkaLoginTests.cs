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

namespace Gaeco.PlatformConfig.Api.Tests.Services.Kafka;

/// <summary>
/// An app logs in to Kafka with its service account and the scope "kafka";
/// EnableKafkaLogin sets both up in Keycloak, for new and for existing clients.
/// </summary>
public class KeycloakClientManagerKafkaLoginTests
{
    private const string Admin = "http://keycloak.test/admin/realms/gaeco";

    /// <summary>A minimal Keycloak admin API holding one client and the client scopes.</summary>
    private sealed class FakeKeycloak : HttpMessageHandler
    {
        public bool ServiceAccountsEnabled { get; set; }
        public bool KafkaScopeExists { get; set; }
        public List<string> Requests { get; } = [];
        public JsonObject? CreatedScope { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var url = request.RequestUri!.ToString();
            Requests.Add($"{request.Method} {url.Replace(Admin, "")}");
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);

            switch (request.Method.Method, url)
            {
                case ("GET", $"{Admin}/clients?clientId=core-access"):
                    return Json("""[{"id":"c1","clientId":"core-access"}]""");
                case ("GET", $"{Admin}/clients?clientId=missing"):
                    return Json("[]");
                case ("GET", $"{Admin}/clients/c1"):
                    return Json($$"""{"id":"c1","clientId":"core-access","serviceAccountsEnabled":{{(ServiceAccountsEnabled ? "true" : "false")}}}""");
                case ("PUT", $"{Admin}/clients/c1"):
                    ServiceAccountsEnabled = JsonNode.Parse(body!)!["serviceAccountsEnabled"]!.GetValue<bool>();
                    return new HttpResponseMessage(HttpStatusCode.NoContent);
                case ("GET", $"{Admin}/client-scopes"):
                    return Json(KafkaScopeExists ? """[{"id":"s0","name":"email"},{"id":"s1","name":"kafka"}]""" : """[{"id":"s0","name":"email"}]""");
                case ("POST", $"{Admin}/client-scopes"):
                    CreatedScope = JsonNode.Parse(body!)!.AsObject();
                    KafkaScopeExists = true;
                    return new HttpResponseMessage(HttpStatusCode.Created);
                case ("PUT", $"{Admin}/clients/c1/optional-client-scopes/s1"):
                    return new HttpResponseMessage(HttpStatusCode.NoContent);
                default:
                    return new HttpResponseMessage(HttpStatusCode.NotFound);
            }
        }

        private static HttpResponseMessage Json(string body) =>
            new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }

    private static KeycloakClientManager CreateSut(FakeKeycloak keycloak)
    {
        var httpClientFactory = Substitute.For<IHttpClientFactory>();
        httpClientFactory.CreateClient("KeycloakClient").Returns(new HttpClient(keycloak));
        return new KeycloakClientManager(
            Options.Create(new KeycloakOptions { Host = "http://keycloak.test", Realm = "gaeco", ClientId = "platformconfig", ClientSecret = "secret", PluginHostClientId = "pluginhost" }),
            httpClientFactory,
            Substitute.For<ILogger<KeycloakClientManager>>(),
            Substitute.For<IKeycloakHelper>());
    }

    [Fact]
    public async Task EnableKafkaLogin_EnablesTheServiceAccountAndAssignsTheKafkaScope()
    {
        var keycloak = new FakeKeycloak { KafkaScopeExists = true };

        Assert.True(await CreateSut(keycloak).EnableKafkaLogin("core-access"));

        Assert.True(keycloak.ServiceAccountsEnabled);
        Assert.Contains("PUT /clients/c1/optional-client-scopes/s1", keycloak.Requests);
    }

    [Fact]
    public async Task EnableKafkaLogin_CreatesTheKafkaScopeWithTheAudienceTheBrokerRequires()
    {
        var keycloak = new FakeKeycloak { ServiceAccountsEnabled = true };

        await CreateSut(keycloak).EnableKafkaLogin("core-access");

        var mapper = keycloak.CreatedScope!["protocolMappers"]!.AsArray().Single()!;
        Assert.Equal("oidc-audience-mapper", mapper["protocolMapper"]!.GetValue<string>());
        Assert.Equal("kafka", mapper["config"]!["included.custom.audience"]!.GetValue<string>());
        Assert.Equal("true", mapper["config"]!["access.token.claim"]!.GetValue<string>());
        Assert.Contains("PUT /clients/c1/optional-client-scopes/s1", keycloak.Requests);
    }

    [Fact]
    public async Task EnableKafkaLogin_ChangesNothing_WhenEverythingIsSetUp()
    {
        var keycloak = new FakeKeycloak { ServiceAccountsEnabled = true, KafkaScopeExists = true };

        await CreateSut(keycloak).EnableKafkaLogin("core-access");

        Assert.DoesNotContain("PUT /clients/c1", keycloak.Requests);
        Assert.DoesNotContain("POST /client-scopes", keycloak.Requests);
    }

    [Fact]
    public async Task EnableKafkaLogin_ReturnsFalse_WhenTheClientDoesNotExist()
    {
        Assert.False(await CreateSut(new FakeKeycloak()).EnableKafkaLogin("missing"));
    }
}
