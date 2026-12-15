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
/// The Keycloak admin calls of the app registration: secrets are read, generated only when missing,
/// and rotated with the client policy that keeps the old one valid for a while.
/// </summary>
public class KeycloakClientManagerAppClientTests
{
    private const string Admin = "http://keycloak.test/admin/realms/gaeco";

    /// <summary>A minimal Keycloak admin API: one client c1 and the client policies.</summary>
    private sealed class FakeKeycloak : HttpMessageHandler
    {
        public string? Secret { get; set; } = "existing-secret";
        public JsonObject Client { get; set; } = JsonNode.Parse(
            """{"id":"c1","clientId":"core-use-case","enabled":true,"serviceAccountsEnabled":true,"secret":"existing-secret","attributes":{"gaeco.app":"true"}}""")!.AsObject();
        public JsonObject Profiles { get; set; } = JsonNode.Parse(
            """{"profiles":[{"name":"other","executors":[]}],"globalProfiles":[{"name":"fapi-1-baseline"}]}""")!.AsObject();
        public JsonObject Policies { get; set; } = JsonNode.Parse("""{"policies":[{"name":"cimd","enabled":true}]}""")!.AsObject();
        public JsonArray RealmManagementMappings { get; set; } = JsonNode.Parse("""[{"id":"r1","name":"query-groups"}]""")!.AsArray();
        public JsonArray RealmManagementScope { get; } = [];
        public JsonArray Scopes { get; } = [];
        public JsonArray AppRolesScope { get; } = [];
        public JsonArray DefaultScopes { get; } = [];
        public List<string> Requests { get; } = [];
        public Dictionary<string, JsonNode> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var url = request.RequestUri!.ToString();
            var call = $"{request.Method} {url.Replace(Admin, "")}";
            Requests.Add(call);
            if (request.Content is not null)
                Bodies[call] = JsonNode.Parse(await request.Content.ReadAsStringAsync(ct))!;

            switch (request.Method.Method, url)
            {
                case ("GET", $"{Admin}/clients/c1/client-secret"):
                    return Json(new JsonObject { ["type"] = "secret", ["value"] = Secret });
                case ("POST", $"{Admin}/clients/c1/client-secret"):
                    Secret = "new-secret";
                    return Json(new JsonObject { ["type"] = "secret", ["value"] = Secret });
                case ("GET", $"{Admin}/clients/c1"):
                    return Json(Client.DeepClone());
                case ("PUT", $"{Admin}/clients/c1"):
                    Client = Bodies[call].AsObject();
                    return new HttpResponseMessage(HttpStatusCode.NoContent);
                case ("POST", $"{Admin}/clients"):
                    return new HttpResponseMessage(HttpStatusCode.Created);
                case ("GET", $"{Admin}/clients?clientId=app-new"):
                    return Json(JsonNode.Parse("""[{"id":"c2","clientId":"app-new"}]""")!);
                case ("GET", $"{Admin}/clients/c1/service-account-user"):
                    return Json(JsonNode.Parse("""{"id":"u1","username":"service-account-core-use-case"}""")!);
                case ("GET", $"{Admin}/clients?clientId=realm-management"):
                    return Json(JsonNode.Parse("""[{"id":"rm","clientId":"realm-management"}]""")!);
                case ("GET", $"{Admin}/users/u1/role-mappings/clients/rm"):
                    return Json(RealmManagementMappings.DeepClone());
                case ("POST", $"{Admin}/users/u1/role-mappings/clients/rm"):
                    foreach (var role in Bodies[call].AsArray())
                        RealmManagementMappings.Add(role!.DeepClone());
                    return new HttpResponseMessage(HttpStatusCode.NoContent);
                case ("GET", $"{Admin}/clients/rm/roles/view-users"):
                    return Json(JsonNode.Parse("""{"id":"r2","name":"view-users"}""")!);
                case ("GET", $"{Admin}/clients/rm/roles/query-groups"):
                    return Json(JsonNode.Parse("""{"id":"r1","name":"query-groups"}""")!);
                case ("GET", $"{Admin}/clients/c1/scope-mappings/clients/rm"):
                    return Json(RealmManagementScope.DeepClone());
                case ("POST", $"{Admin}/clients/c1/scope-mappings/clients/rm"):
                    foreach (var role in Bodies[call].AsArray())
                        RealmManagementScope.Add(role!.DeepClone());
                    return new HttpResponseMessage(HttpStatusCode.NoContent);
                case ("GET", $"{Admin}/clients/c1/roles"):
                    return Json(JsonNode.Parse("""[{"id":"a1","name":"admin"},{"id":"a2","name":"user"}]""")!);
                case ("GET", $"{Admin}/clients/c1/roles/admin"):
                    return Json(JsonNode.Parse("""{"id":"a1","name":"admin"}""")!);
                case ("GET", $"{Admin}/clients/c1/roles/user"):
                    return Json(JsonNode.Parse("""{"id":"a2","name":"user"}""")!);
                case ("GET", $"{Admin}/client-scopes"):
                    return Json(Scopes.DeepClone());
                case ("POST", $"{Admin}/client-scopes"):
                    var scope = Bodies[call].DeepClone().AsObject();
                    scope["id"] = "s1";
                    Scopes.Add(scope);
                    return new HttpResponseMessage(HttpStatusCode.Created);
                case ("GET", $"{Admin}/clients/c1/default-client-scopes"):
                    return Json(DefaultScopes.DeepClone());
                case ("PUT", $"{Admin}/clients/c1/default-client-scopes/kc"):
                    DefaultScopes.Add(new JsonObject { ["id"] = "kc", ["name"] = KeycloakClientManager.AdminApiScope });
                    return new HttpResponseMessage(HttpStatusCode.NoContent);
                case ("GET", $"{Admin}/client-scopes/s1/scope-mappings/clients/c1"):
                    return Json(AppRolesScope.DeepClone());
                case ("POST", $"{Admin}/client-scopes/s1/scope-mappings/clients/c1"):
                    foreach (var role in Bodies[call].AsArray())
                        AppRolesScope.Add(role!.DeepClone());
                    return new HttpResponseMessage(HttpStatusCode.NoContent);
                case ("GET", $"{Admin}/client-policies/profiles"):
                    return Json(Profiles.DeepClone());
                case ("PUT", $"{Admin}/client-policies/profiles"):
                    Profiles = Bodies[call].AsObject();
                    return new HttpResponseMessage(HttpStatusCode.NoContent);
                case ("GET", $"{Admin}/client-policies/policies"):
                    return Json(Policies.DeepClone());
                case ("PUT", $"{Admin}/client-policies/policies"):
                    Policies = Bodies[call].AsObject();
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
        httpClientFactory.CreateClient("KeycloakClient").Returns(new HttpClient(keycloak));
        return new KeycloakClientManager(
            Options.Create(new KeycloakOptions { Host = "http://keycloak.test", Realm = "gaeco", ClientId = "platformconfig", ClientSecret = "secret", PluginHostClientId = "pluginhost" }),
            httpClientFactory,
            Substitute.For<ILogger<KeycloakClientManager>>(),
            Substitute.For<IKeycloakHelper>());
    }

    [Fact]
    public async Task GetSecret_ReturnsTheSecret_OrNullWithoutOne()
    {
        Assert.Equal("existing-secret", await CreateSut(new FakeKeycloak()).GetSecret("c1"));
        Assert.Null(await CreateSut(new FakeKeycloak { Secret = null }).GetSecret("c1"));
    }

    /// <summary>The package's secret replaces the client's; the rest of the client stays as it is.</summary>
    [Fact]
    public async Task SetSecret_WritesTheSecretIntoTheClient()
    {
        var keycloak = new FakeKeycloak();

        await CreateSut(keycloak).SetSecret("c1", "from-the-package");

        Assert.Equal("from-the-package", keycloak.Client["secret"]!.GetValue<string>());
        Assert.Equal("core-use-case", keycloak.Client["clientId"]!.GetValue<string>());
        Assert.DoesNotContain("POST /clients/c1/client-secret", keycloak.Requests);
    }

    /// <summary>Without full scope a role reaches the token only with its scope mapping on the client.</summary>
    [Fact]
    public async Task AssignRealmManagementRoles_AssignsAndMapsOnlyTheMissingRoles()
    {
        var keycloak = new FakeKeycloak();
        var sut = CreateSut(keycloak);

        await sut.AssignRealmManagementRoles("c1", ["query-groups", "view-users"]);
        await sut.AssignRealmManagementRoles("c1", ["query-groups", "view-users"]);

        Assert.Equal(["POST /users/u1/role-mappings/clients/rm", "POST /clients/c1/scope-mappings/clients/rm"],
            keycloak.Requests.Where(r => r.StartsWith("POST ")));
        Assert.Equal("""[{"id":"r2","name":"view-users"}]""",
            keycloak.Bodies["POST /users/u1/role-mappings/clients/rm"].ToJsonString());
        Assert.Equal(["query-groups", "view-users"],
            keycloak.RealmManagementScope.Select(role => role!["name"]!.GetValue<string>()));
    }

    /// <summary>From Keycloak 26.8.2 on the Admin API answers only tokens with the scope kc-admin-api.</summary>
    [Fact]
    public async Task AssignRealmManagementRoles_AddsTheAdminApiScopeOnce_WhereTheRealmHasIt()
    {
        var keycloak = new FakeKeycloak();
        keycloak.Scopes.Add(new JsonObject { ["id"] = "kc", ["name"] = KeycloakClientManager.AdminApiScope });
        var sut = CreateSut(keycloak);

        await sut.AssignRealmManagementRoles("c1", ["query-groups"]);
        await sut.AssignRealmManagementRoles("c1", ["query-groups"]);

        Assert.Single(keycloak.Requests, r => r == "PUT /clients/c1/default-client-scopes/kc");
    }

    [Fact]
    public async Task AssignRealmManagementRoles_WithoutTheAdminApiScopeInTheRealm_AddsNoScope()
    {
        var keycloak = new FakeKeycloak();

        await CreateSut(keycloak).AssignRealmManagementRoles("c1", ["query-groups"]);

        Assert.DoesNotContain(keycloak.Requests, r => r.Contains("default-client-scopes/"));
    }

    /// <summary>
    /// The client loses full scope, and its roles go into the scope app-roles, which the PluginHost's clients have:
    /// the user token keeps the licence, the exchanged token the app's roles.
    /// </summary>
    [Fact]
    public async Task LimitTokenRoles_TurnsOffFullScope_AndMapsTheRolesIntoTheScopeAppRoles()
    {
        var keycloak = new FakeKeycloak();
        var sut = CreateSut(keycloak);

        await sut.LimitTokenRoles("c1");
        await sut.LimitTokenRoles("c1");

        Assert.False(keycloak.Client["fullScopeAllowed"]!.GetValue<bool>());
        Assert.Null(keycloak.Bodies["PUT /clients/c1"]["secret"]);
        Assert.Equal(KeycloakAppClient.AppRolesScope, Assert.Single(keycloak.Scopes)!["name"]!.GetValue<string>());
        Assert.Equal(["admin", "user"], keycloak.AppRolesScope.Select(role => role!["name"]!.GetValue<string>()));
        Assert.Equal(["PUT /clients/c1", "POST /client-scopes", "POST /client-scopes/s1/scope-mappings/clients/c1"],
            keycloak.Requests.Where(r => r.StartsWith("PUT ") || r.StartsWith("POST ")));
    }

    [Fact]
    public async Task CreateAppClient_CreatesAConfidentialMarkedClient()
    {
        var keycloak = new FakeKeycloak();

        Assert.Equal("c2", await CreateSut(keycloak).CreateAppClient("app-new", serviceAccount: false));

        var client = keycloak.Bodies["POST /clients"];
        Assert.Equal("app-new", client["clientId"]!.GetValue<string>());
        Assert.False(client["publicClient"]!.GetValue<bool>());
        Assert.False(client["serviceAccountsEnabled"]!.GetValue<bool>());
        Assert.False(client["standardFlowEnabled"]!.GetValue<bool>());
        Assert.Equal("true", client["attributes"]![KeycloakAppClient.AppAttribute]!.GetValue<string>());
        Assert.False(client["fullScopeAllowed"]!.GetValue<bool>());
        Assert.Null(client["secret"]);
    }

    /// <summary>Local mode creates a client with the configured secret.</summary>
    [Fact]
    public async Task CreateAppClient_SetsAGivenSecret()
    {
        var keycloak = new FakeKeycloak();

        await CreateSut(keycloak).CreateAppClient("app-new", serviceAccount: true, secret: "local-secret");

        var client = keycloak.Bodies["POST /clients"];
        Assert.Equal("local-secret", client["secret"]!.GetValue<string>());
        Assert.True(client["serviceAccountsEnabled"]!.GetValue<bool>());
    }

    /// <summary>An update never sends the secret, so it cannot overwrite it.</summary>
    [Fact]
    public async Task UpdateAppClient_WritesWithoutTheSecret_AndMarksTheClient()
    {
        var keycloak = new FakeKeycloak();
        keycloak.Client.Remove("attributes");

        await CreateSut(keycloak).UpdateAppClient("c1", enabled: false, serviceAccount: true);

        var written = keycloak.Bodies["PUT /clients/c1"];
        Assert.Null(written["secret"]);
        Assert.False(written["enabled"]!.GetValue<bool>());
        Assert.Equal("true", written["attributes"]![KeycloakAppClient.AppAttribute]!.GetValue<string>());
    }

    [Fact]
    public async Task UpdateAppClient_WritesNothing_WhenAllIsSoAlready()
    {
        var keycloak = new FakeKeycloak();

        await CreateSut(keycloak).UpdateAppClient("c1", enabled: true, serviceAccount: true);

        Assert.DoesNotContain("PUT /clients/c1", keycloak.Requests);
    }
}
