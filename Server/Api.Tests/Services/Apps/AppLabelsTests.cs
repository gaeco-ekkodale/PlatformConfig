// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Gaeco.PlatformConfig.Api.Services.Apps;

namespace Gaeco.PlatformConfig.Api.Tests.Services.Apps;

public class AppLabelsTests
{
    private static Dictionary<string, Dictionary<string, string?>> Services(
        params (string Service, (string Key, string? Value)[] Labels)[] services) =>
        services.ToDictionary(s => s.Service, s => s.Labels.ToDictionary(l => l.Key, l => l.Value));

    private static List<string> Errors(Dictionary<string, Dictionary<string, string?>> services)
    {
        var exception = Assert.Throws<AppRegistrationException>(() => AppLabels.Parse(services));
        Assert.Equal(400, exception.StatusCode);
        return [.. exception.Errors];
    }

    /// <summary>The example "core-use-case" of the concept: server and frontend share one client id, the repo name.</summary>
    [Fact]
    public void Parse_GivesServerAndFrontendOneClient_WithTheUnionOfTheirLabels()
    {
        var clients = AppLabels.Parse(Services(
            ("usecase-server", [("app.client", "core-use-case"), ("app.client.kafka", "true"), ("app.client.role.admin", "Darf Use Cases verwalten")]),
            ("usecase-client", [("app.client", "core-use-case"), ("app.mfe.displayName", "UseCases"), ("app.mfe.route", "/usecase"), ("app.mfe.entrypointPath", "/assets/remoteEntry.js")])));

        var client = Assert.Single(clients);
        Assert.Equal("core-use-case", client.ClientId);
        Assert.Equal(["usecase-server"], client.BackendServices);
        Assert.True(client.HasBackend);
        Assert.True(client.Mfe);
        Assert.True(client.Kafka);
        Assert.False(client.Inbox);
        Assert.Equal(new Dictionary<string, string>
        {
            ["admin"] = "Darf Use Cases verwalten",
            [AppLabels.UserRole] = AppLabels.UserRoleDescription,
        }, client.Roles);
    }

    /// <summary>The secret comes apart from the client, which is stored; its value is in no error.</summary>
    [Fact]
    public void Parse_ReturnsTheSecretOfTheBackends_ApartFromTheClient()
    {
        var clients = AppLabels.Parse(Services(
            ("usecase-server", [("app.client", "core-use-case"), ("app.client.secret", "s3cret")]),
            ("usecase-worker", [("app.client", "core-use-case"), ("app.client.secret", "s3cret")]),
            ("usecase-client", [("app.client", "core-use-case"), ("app.mfe.route", "/usecase")])), out var secrets, secretsRequired: true);

        Assert.Equal(new Dictionary<string, string> { ["core-use-case"] = "s3cret" }, secrets);
        Assert.DoesNotContain("s3cret", System.Text.Json.JsonSerializer.Serialize(clients));
    }

    [Fact]
    public void Parse_RefusesAMissingSecretWhereRequired_DifferentValues_AndOneOnAnMfe()
    {
        var exception = Assert.Throws<AppRegistrationException>(() => AppLabels.Parse(Services(
            ("a-server", [("app.client", "app-a")]),
            ("b-server", [("app.client", "app-b"), ("app.client.secret", "one")]),
            ("b-worker", [("app.client", "app-b"), ("app.client.secret", "two")]),
            ("c-client", [("app.client", "app-c"), ("app.mfe.route", "/c"), ("app.client.secret", "three")])), out _, secretsRequired: true));

        Assert.Equal(400, exception.StatusCode);
        Assert.Equal(3, exception.Errors.Count);
        Assert.Contains(exception.Errors, e => e.StartsWith("Client app-a: its backend services (a-server) need app.client.secret"));
        Assert.Contains(exception.Errors, e => e.StartsWith("Client app-b: its backend services name different values"));
        Assert.Contains(exception.Errors, e => e.StartsWith("Service 'c-client': app.client.secret belongs on the backend services"));
        Assert.DoesNotContain(exception.Errors, e => e.Contains("one") || e.Contains("two") || e.Contains("three"));
    }

    /// <summary>The snapshot does not require it: clients of stacks without the label are still completed.</summary>
    [Fact]
    public void Parse_WithoutRequiredSecrets_AcceptsABackendWithoutOne()
    {
        var client = Assert.Single(AppLabels.Parse(Services(("a-server", [("app.client", "app-a")])), out var secrets));

        Assert.True(client.HasBackend);
        Assert.Empty(secrets);
    }

    /// <summary>The example "app-excel" of the concept: two client ids, each with its own inbox.</summary>
    [Fact]
    public void Parse_GivesEachClientIdItsOwnClient()
    {
        var clients = AppLabels.Parse(Services(
            ("excel-server", [("app.client", "app-excel"), ("app.client.kafka", "true"), ("app.client.inbox", "true")]),
            ("excel-worker", [("app.client", "app-excel-worker"), ("app.client.kafka", "true"), ("app.client.inbox", "TRUE")])));

        Assert.Equal(["app-excel", "app-excel-worker"], clients.Select(c => c.ClientId));
        Assert.All(clients, c => Assert.True(c.Kafka && c.Inbox && c.HasBackend && !c.Mfe));
        Assert.All(clients, c => Assert.Empty(c.Roles));
    }

    [Fact]
    public void Parse_TakesTheUnionOverTheServicesOfAClient()
    {
        var clients = AppLabels.Parse(Services(
            ("api", [("app.client", "app-map"), ("app.client.role.viewer", "Sees maps")]),
            ("tiles", [("app.client", "app-map"), ("app.client.kafka", "true"), ("app.client.role.viewer", "Sees maps"), ("app.client.role.editor", "")]),
            ("ui", [("app.client", "app-map"), ("app.mfe.route", "/map")])));

        var client = Assert.Single(clients);
        Assert.Equal(["api", "tiles"], client.BackendServices);
        Assert.True(client.Kafka);
        Assert.Equal(["editor", "user", "viewer"], client.Roles.Keys);
    }

    /// <summary>A client of MFE containers only has no backend: no service account, no secret.</summary>
    [Fact]
    public void Parse_GivesAFrontendWithoutBackendNoBackendServices()
    {
        var client = Assert.Single(AppLabels.Parse(Services(
            ("homepage-client", [("app.client", "core-homepage"), ("app.mfe.entrypointPath", "/assets/remoteEntry.js")]))));

        Assert.False(client.HasBackend);
        Assert.True(client.Mfe);
        Assert.Equal([AppLabels.UserRole], client.Roles.Keys);
    }

    [Fact]
    public void Parse_IgnoresServicesWithoutAppClient_AndForeignAppLabels()
    {
        var clients = AppLabels.Parse(Services(
            ("usecase-postgres", []),
            ("usecase-server", [("app.client", "core-use-case"), ("app.other", "x")])));

        Assert.Equal("core-use-case", Assert.Single(clients).ClientId);
    }

    [Fact]
    public void Parse_ReportsEveryError()
    {
        var errors = Errors(Services(
            ("a", [("app.client", "Worker")]),
            ("b", [("app.client.kafka", "true")]),
            ("c", [("app.mfe.route", "/c")]),
            ("d", [("app.client", "app-d"), ("app.mfe.id", "app-usecase"), ("app.mfe.route", "/d")]),
            ("e", [("app.client", "app-e"), ("app.client.kafka", "yes"), ("app.client.unknown", "x"), ("app.client.role.Admin", "")]),
            ("f", [("app.client", "app-f"), ("app.client.inbox", "true")]),
            ("g", [("app.client", "app-g"), ("app.client.role.admin", "one")]),
            ("h", [("app.client", "app-g"), ("app.client.role.admin", "two")]),
            ("i", [("app.client", "app-i"), ("app.client.role.user", "")])));

        Assert.Equal(
        [
            "Service 'a': the client id 'Worker' in app.client must be core-<slug> or app-<slug>, the slug lowercase letters and digits in parts joined by single '-', starting with a letter.",
            "Service 'b': app.client.kafka needs app.client on the same service.",
            "Service 'c': an MFE needs app.client.",
            "Service 'd': app.mfe.id is no longer used; the plugin id is the client id from app.client.",
            "Service 'e': app.client.kafka must be 'true' or 'false', not 'yes'.",
            "Service 'e': unknown label app.client.unknown.",
            "Service 'e': the role 'Admin' may contain only lowercase letters, digits and '-'.",
            "Client app-g: the role admin has two different descriptions.",
            "Service 'i': the role user is the platform's; every client with an MFE gets it.",
            "Client app-f: app.client.inbox needs app.client.kafka.",
        ], errors);
    }

    /// <summary>The client id is required: the identity does not come from the package.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Parse_RefusesAnEmptyClientId(string? id) =>
        Assert.Equal(["Service 's': app.client needs the client id, the repo name, e.g. app.client: core-use-case."],
            Errors(Services(("s", [("app.client", id)]))));

    [Theory]
    [InlineData("usecase")]
    [InlineData("use-case")]
    [InlineData("tools-app-registry")]
    [InlineData("core")]
    [InlineData("app-")]
    [InlineData("core-Usecase")]
    [InlineData("core-use.case")]
    [InlineData("core-use_case")]
    [InlineData("core-use-")]
    [InlineData("core-use--case")]
    [InlineData("core-1case")]
    [InlineData("core-use case")]
    public void ClientIdErrors_RefusesAnIdThatIsNoModule(string id) =>
        Assert.Equal([$"the client id '{id}' in app.client must be core-<slug> or app-<slug>, the slug lowercase letters and digits in parts joined by single '-', starting with a letter."],
            AppLabels.ClientIdErrors(id));

    [Theory]
    [InlineData("core-use-case")]
    [InlineData("core-plugin-host-client")]
    [InlineData("app-excel-worker")]
    [InlineData("app-a1-b2-c3")]
    [InlineData("app-orchestrator")]
    public void ClientIdErrors_AcceptsAModuleId(string id) =>
        Assert.Empty(AppLabels.ClientIdErrors(id));

    /// <summary><c>graph</c> is the router's namespace, <c>debug</c> the PluginHost's debug API: no module gets them.</summary>
    [Theory]
    [InlineData("core-graph")]
    [InlineData("app-graph")]
    [InlineData("core-debug")]
    [InlineData("app-debug")]
    public void Parse_RefusesAReservedClientId(string id) =>
        Assert.Equal([$"Service 's': the client id {id} is reserved."],
            Errors(Services(("s", [("app.client", id)]))));

    /// <summary>The servers a plugin calls besides its own: client ids as in app.client, the union over the services.</summary>
    [Fact]
    public void Parse_ReadsTheAudiencesOfAPlugin()
    {
        var client = Assert.Single(AppLabels.Parse(Services(
            ("homepage-client", [("app.client", "core-homepage"), ("app.mfe.route", "/"), ("app.client.audiences", "core-ontology, core-access,core-guideline")]),
            ("homepage-proxy", [("app.client", "core-homepage"), ("app.client.audiences", "core-access")]))));

        Assert.Equal(["core-access", "core-guideline", "core-ontology"], client.Audiences);
    }

    [Fact]
    public void Parse_GivesAClientWithoutTheLabelNoAudiences() =>
        Assert.Empty(Assert.Single(AppLabels.Parse(Services(
            ("usecase-client", [("app.client", "core-use-case"), ("app.mfe.route", "/usecase")])))).Audiences);

    [Fact]
    public void Parse_RefusesInvalidAudiences()
    {
        var errors = Errors(Services(
            ("a", [("app.client", "app-a"), ("app.mfe.route", "/a"), ("app.client.audiences", "core-access,,core-ontology")]),
            ("b", [("app.client", "app-b"), ("app.mfe.route", "/b"), ("app.client.audiences", "Access,access,app-graph,core-access")]),
            ("c", [("app.client", "app-c"), ("app.mfe.route", "/c"), ("app.client.audiences", "app-c")]),
            ("d", [("app.client", "app-d"), ("app.client.audiences", "core-access")]),
            ("e", [("app.client", "app-e"), ("app.mfe.route", "/e"), ("app.client.audiences", "")])));

        Assert.Equal(
        [
            "Service 'a': app.client.audiences needs client ids separated by ',', e.g. app.client.audiences: core-access,core-ontology.",
            "Service 'b': app.client.audiences names 'Access', which is no valid client id in app.client.",
            "Service 'b': app.client.audiences names 'access', which is no valid client id in app.client.",
            "Service 'b': app.client.audiences names 'app-graph', which is no valid client id in app.client.",
            "Service 'c': app.client.audiences names the client's own server 'app-c', which is always in the audience.",
            "Service 'e': app.client.audiences needs client ids separated by ',', e.g. app.client.audiences: core-access,core-ontology.",
            "Client app-d: app.client.audiences needs an MFE of the client; it names the servers its plugin calls.",
        ], errors);
    }
}
