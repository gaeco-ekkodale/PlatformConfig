// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Gaeco.PlatformConfig.Api.Core.Options;
using Gaeco.PlatformConfig.Api.Services.Apps;
using Gaeco.PlatformConfig.Api.Services.Interfaces.Kafka;
using Gaeco.PlatformConfig.Api.Services.Kafka;
using Gaeco.PlatformConfig.Domain.Models;

namespace Gaeco.PlatformConfig.Api.Tests.Services.Apps;

/// <summary>
/// A deployment first only adds (prepare), removes what is no longer declared once the stack runs (commit),
/// and takes back its additions when it failed (abort). Names belong to one package; the snapshot completes the
/// clients no deployment manages.
/// </summary>
public class AppRegistrationServiceTests
{
    private const string ServerClientId = "app-platform-server";

    private readonly FakeKeycloak _keycloak = new();
    private readonly FakeAppRegistrations _registrations = new();
    private readonly IKafkaAccess _kafka = Substitute.For<IKafkaAccess>();
    private readonly AppClientSecrets _secrets = new();
    private readonly AppRegistrationService _sut;

    public AppRegistrationServiceTests()
    {
        _kafka.ReconcileAsync().Returns(true);
        _sut = Service(new AppsOptions(), Environments.Development);
    }

    private AppRegistrationService Service(AppsOptions options, string environmentName)
    {
        var environment = Substitute.For<IHostEnvironment>();
        environment.EnvironmentName.Returns(environmentName);
        var keycloak = new KeycloakOptions
        {
            Host = "http://keycloak", Realm = "gaeco", ClientId = ServerClientId, ClientSecret = "server-secret",
        };
        return new AppRegistrationService(_registrations, _keycloak, _kafka, Options.Create(options),
            Options.Create(keycloak), environment, _secrets, TimeProvider.System, NullLogger<AppRegistrationService>.Instance);
    }

    private AppRegistrationService LocalMode(string environmentName = "Development") =>
        Service(new AppsOptions { CreateMissingClients = true }, environmentName);

    /// <summary>The labels of the services; a backend names its client's secret as the packages do.</summary>
    private static Dictionary<string, Dictionary<string, string?>> Services(
        params (string Service, (string Key, string? Value)[] Labels)[] services) =>
        services.ToDictionary(s => s.Service, s => WithSecret(s.Labels.ToDictionary(l => l.Key, l => l.Value)));

    private static Dictionary<string, string?> WithSecret(Dictionary<string, string?> labels)
    {
        if (labels.TryGetValue(AppLabels.Client, out var name) && !labels.ContainsKey(AppLabels.Secret)
            && !labels.Keys.Any(key => key.StartsWith(AppLabels.MfePrefix, StringComparison.Ordinal)))
            labels[AppLabels.Secret] = Secret(name);
        return labels;
    }

    private static string Secret(string? name) => $"secret-{name}";

    /// <summary>The package "core-use-case" of the concept.</summary>
    private static Dictionary<string, Dictionary<string, string?>> UseCase(params string[] roles) => Services(
        ("usecase-server", [("app.client", "core-use-case"), ("app.client.kafka", "true"), .. roles.Select(r => ($"app.client.role.{r}", (string?)$"Role {r}"))]),
        ("usecase-client", [("app.client", "core-use-case"), ("app.mfe.route", "/usecase"), ("app.mfe.entrypointPath", "/assets/remoteEntry.js")]));

    /// <summary>Version 1 of "core-use-case": roles admin and viewer, plus the side client core-use-case-worker with Kafka.</summary>
    private static Dictionary<string, Dictionary<string, string?>> Version1()
    {
        var services = UseCase("admin", "viewer");
        services["usecase-worker"] = WithSecret(new() { ["app.client"] = "core-use-case-worker", ["app.client.kafka"] = "true" });
        return services;
    }

    /// <summary>Version 2 of "core-use-case": version 1 plus the role editor and the client core-use-case-import.</summary>
    private static Dictionary<string, Dictionary<string, string?>> Version2()
    {
        var services = Version1();
        services["usecase-server"]["app.client.role.editor"] = "Role editor";
        services["usecase-import"] = WithSecret(new() { ["app.client"] = "core-use-case-import" });
        return services;
    }

    private async Task InstallVersion1Async()
    {
        await _sut.PrepareAsync("core-use-case", "op-1", "core-use-case", Version1());
        await _sut.CommitAsync("core-use-case", "op-1");
    }

    private IReadOnlyCollection<KafkaApp> KafkaApps() =>
        KafkaAccess.Apps(_registrations.GetRegistrations(), _registrations.GetPreparedDeployments(), _registrations.GetObservations());

    private string? OwnerOf(string clientId) => _registrations.GetOwner(clientId)?.PackageId;

    [Fact]
    public async Task Prepare_CreatesTheClient_WithTheSecretOfItsLabel_AndReturnsNoVariables()
    {
        var environment = await _sut.PrepareAsync("core-use-case", "op-1", "core-use-case", UseCase("admin"));

        var client = _keycloak.Clients["core-use-case"];
        Assert.True(client.Enabled && client.ServiceAccount && client.KafkaScope && client.Marked);
        Assert.Equal(new Dictionary<string, string>
        {
            ["admin"] = "Role admin",
            [AppLabels.UserRole] = AppLabels.UserRoleDescription,
        }, client.Roles);
        Assert.Equal(["admin", "user"], client.AdminGroupRoles.Order());
        Assert.False(client.FullScope);
        Assert.Equal(["admin", "user"], client.AppRolesScope.Order());
        Assert.Equal(["core-use-case"], _keycloak.Audiences);
        Assert.Equal(1, _keycloak.TokenExchangeEnsured);
        Assert.Equal(Secret("core-use-case"), client.Secret);
        Assert.Empty(environment);
        // The secret stays in memory only: the stored deployment has no trace of it.
        Assert.DoesNotContain(Secret("core-use-case"), System.Text.Json.JsonSerializer.Serialize(_registrations.Deployments));
        Assert.Equal([new KafkaApp("core-use-case", false)], KafkaApps());
        await _kafka.Received(1).ReconcileAsync();
    }

    /// <summary>
    /// A frontend without backend: token exchange only, no service account, no secret delivered. The role user
    /// the registration creates goes to the group Admin like every role it creates for a plugin.
    /// </summary>
    [Fact]
    public async Task Prepare_GivesAFrontendOnlyClientNoServiceAccountAndNoVariables()
    {
        var environment = await _sut.PrepareAsync("core-homepage", "op-1", "core-homepage", Services(
            ("homepage-client", [("app.client", "core-homepage"), ("app.mfe.route", "/")])));

        Assert.Empty(environment);
        Assert.False(_keycloak.Clients["core-homepage"].ServiceAccount);
        Assert.Equal(["user"], _keycloak.Clients["core-homepage"].AdminGroupRoles);
        Assert.Empty(_keycloak.Audiences);
        await _kafka.DidNotReceive().ReconcileAsync();
    }

    /// <summary>An existing client gets the secret of the package's label.</summary>
    [Fact]
    public async Task Prepare_SetsTheSecretOfTheLabel_OnAnExistingClient_AndRecordsOnlyWhatItAdded()
    {
        _keycloak.Add("core-use-case", secret: "dev-secret", roles: "admin");

        await _sut.PrepareAsync("core-use-case", "op-1", "core-use-case", UseCase("admin", "editor"));

        Assert.Equal(Secret("core-use-case"), _keycloak.Clients["core-use-case"].Secret);
        var added = Assert.Single(_registrations.Deployments.Single().Added);
        Assert.False(added.Created);
        Assert.True(added.ServiceAccount);
        Assert.True(added.KafkaScope);
        Assert.Equal(["editor", "user"], added.Roles.Order());
    }

    [Fact]
    public async Task Prepare_IsIdempotentPerOperation()
    {
        var first = await _sut.PrepareAsync("core-use-case", "op-1", "core-use-case", UseCase("admin"));
        var second = await _sut.PrepareAsync("core-use-case", "op-1", "core-use-case", UseCase("admin"));

        Assert.Empty(first);
        Assert.Empty(second);
        var added = Assert.Single(Assert.Single(_registrations.Deployments).Added);
        Assert.True(added.Created);
        Assert.Equal(["admin", "user"], added.Roles.Order());
    }

    /// <summary>
    /// A failed update: the AppOrchestrator starts the previous version under the same operation id and aborts.
    /// </summary>
    [Fact]
    public async Task Prepare_WithOtherLabels_AddsWhatTheyNeed_AndAbortTakesBackTheAdditionsOfAllPrepares()
    {
        _keycloak.Add("core-use-case", secret: "dev-secret", roles: "admin");
        await _sut.PrepareAsync("core-use-case", "op-1", "core-use-case", UseCase("admin"));

        await _sut.PrepareAsync("core-use-case", "op-1", "core-use-case", Version2());

        Assert.Equal(["admin", "editor", "user", "viewer"], _keycloak.Clients["core-use-case"].Roles.Keys.Order());
        Assert.True(_keycloak.Clients.ContainsKey("core-use-case-import"));
        Assert.Equal(Secret("core-use-case"), _keycloak.Clients["core-use-case"].Secret);
        var deployment = Assert.Single(_registrations.Deployments);
        Assert.Equal(3, deployment.Clients.Count);
        Assert.Equal(["editor", "user", "viewer"], deployment.Added.Single(a => a.ClientId == "core-use-case").Roles.Order());

        await _sut.AbortAsync("core-use-case", "op-1");

        var client = _keycloak.Clients["core-use-case"];
        Assert.Equal(["admin"], client.Roles.Keys);
        Assert.Equal("dev-secret", client.Secret);
        Assert.False(client.ServiceAccount || client.KafkaScope);
        Assert.Equal(["core-use-case"], _keycloak.Clients.Keys);
        Assert.Empty(KafkaApps());
        Assert.Empty(_registrations.Owners);
    }

    [Fact]
    public async Task Prepare_WithOtherLabels_ThenCommit_AppliesTheLabelsOfTheLastPrepare()
    {
        await InstallVersion1Async();
        await _sut.PrepareAsync("core-use-case", "op-2", "core-use-case", UseCase("admin"));

        await _sut.PrepareAsync("core-use-case", "op-2", "core-use-case", Version2());
        await _sut.CommitAsync("core-use-case", "op-2");

        Assert.Equal(["admin", "editor", "user", "viewer"], _keycloak.Clients["core-use-case"].Roles.Keys.Order());
        Assert.Equal(["core-use-case", "core-use-case-import", "core-use-case-worker"], _keycloak.Clients.Keys.Order());
        Assert.Equal(["core-use-case", "core-use-case-import", "core-use-case-worker"],
            _registrations.GetRegistration("core-use-case")!.Clients.Select(c => c.ClientId).Order());
    }

    /// <summary>The previous version under the same operation id, then commit: what the new version added is gone.</summary>
    [Fact]
    public async Task Prepare_BackToThePreviousLabels_ThenCommit_RemovesWhatTheFirstPrepareAdded()
    {
        await InstallVersion1Async();
        await _sut.PrepareAsync("core-use-case", "op-2", "core-use-case", Version2());

        await _sut.PrepareAsync("core-use-case", "op-2", "core-use-case", Version1());
        await _sut.CommitAsync("core-use-case", "op-2");

        Assert.Equal(["admin", "user", "viewer"], _keycloak.Clients["core-use-case"].Roles.Keys.Order());
        Assert.Equal(["core-use-case", "core-use-case-worker"], _keycloak.Clients.Keys.Order());
        Assert.Null(OwnerOf("core-use-case-import"));
    }

    [Fact]
    public async Task Prepare_RefusesAnOperationOfAnotherPackage_AndOneNoLongerPrepared()
    {
        await _sut.PrepareAsync("core-use-case", "op-1", "core-use-case", UseCase("admin"));
        Assert.Equal(409, (await Assert.ThrowsAsync<AppRegistrationException>(
            () => _sut.PrepareAsync("core-homepage", "op-1", "core-homepage", Services(("homepage-client", [("app.client", "core-homepage")]))))).StatusCode);

        await _sut.AbortAsync("core-use-case", "op-1");
        Assert.Equal(409, (await Assert.ThrowsAsync<AppRegistrationException>(
            () => _sut.PrepareAsync("core-use-case", "op-1", "core-use-case", UseCase("admin")))).StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Worker")]
    [InlineData("worker--2")]
    public async Task Prepare_RefusesAnEmptyOrMalformedName_WithoutTouchingKeycloak(string? name)
    {
        var exception = await Assert.ThrowsAsync<AppRegistrationException>(() => _sut.PrepareAsync("core-use-case", "op-1", "core-use-case",
            Services(("usecase-server", [("app.client", name)]))));

        Assert.Equal(400, exception.StatusCode);
        Assert.StartsWith("Service 'usecase-server': ", Assert.Single(exception.Errors));
        Assert.Empty(_keycloak.Clients);
        Assert.Empty(_registrations.Deployments);
    }

    [Fact]
    public async Task Prepare_RefusesAnInvalidPackageId()
    {
        var exception = await Assert.ThrowsAsync<AppRegistrationException>(() => _sut.PrepareAsync("Use.Case", "op-1", "core-use-case",
            Services(("usecase-server", [("app.client", "core-use-case")]))));

        Assert.Equal(400, exception.StatusCode);
    }

    /// <summary>The first package that declares a free name owns it; another package is refused.</summary>
    [Fact]
    public async Task Prepare_ClaimsAFreeName_AndRefusesItForAnotherPackage()
    {
        await _sut.PrepareAsync("excel", "op-1", "excel", Services(("excel-worker", [("app.client", "app-excel-worker")])));
        Assert.Equal("excel", OwnerOf("app-excel-worker"));
        Assert.True(_registrations.Deployments.Single().Added.Single().Claimed);

        var exception = await Assert.ThrowsAsync<AppRegistrationException>(() => _sut.PrepareAsync("excel-worker", "op-2", "excel-worker",
            Services(("server", [("app.client", "app-excel-worker")]))));

        Assert.Equal(409, exception.StatusCode);
        Assert.Equal(["The client app-excel-worker belongs to the package excel; choose another name in app.client."], exception.Errors);
        Assert.Single(_registrations.Deployments);
    }

    /// <summary>The core clients of the realm export belong to their packages from the start; nobody else gets them.</summary>
    [Theory]
    [InlineData("core-use-case", "The client core-use-case belongs to the package core-use-case; choose another name in app.client.")]
    [InlineData("app-orchestrator", "The client app-orchestrator belongs to the platform; choose another name in app.client.")]
    public async Task Prepare_RefusesAPlatformClientForAnotherPackage(string name, string error)
    {
        var exception = await Assert.ThrowsAsync<AppRegistrationException>(() => _sut.PrepareAsync("other", "op-1", "other",
            Services(("server", [("app.client", name)]))));

        Assert.Equal(409, exception.StatusCode);
        Assert.Equal([error], exception.Errors);
        Assert.Empty(_keycloak.Clients);
    }

    /// <summary>The server's own realm-admin client (Keycloak:ClientId): no package gets its secret.</summary>
    [Fact]
    public async Task Prepare_RefusesTheServersOwnClient()
    {
        _keycloak.Add(ServerClientId, secret: "server-secret", serviceAccount: true);

        var exception = await Assert.ThrowsAsync<AppRegistrationException>(() => _sut.PrepareAsync("other", "op-1", "other",
            Services(("server", [("app.client", "app-platform-server")]))));

        Assert.Equal(400, exception.StatusCode);
        Assert.Equal(["The client id app-platform-server is reserved for the PlatformConfig Server."], exception.Errors);
        Assert.Empty(_registrations.Deployments);
    }

    /// <summary>A side client &lt;package id&gt;-&lt;part&gt; gets no inbox: only the module's own client has one.</summary>
    [Fact]
    public async Task Prepare_RefusesAnInboxOnASideClient()
    {
        var exception = await Assert.ThrowsAsync<AppRegistrationException>(() => _sut.PrepareAsync("app-excel", "op-1", "excel",
            Services(("excel-worker", [("app.client", "app-excel-worker"), ("app.client.kafka", "true"), ("app.client.inbox", "true")]))));

        Assert.Equal(400, exception.StatusCode);
        Assert.Equal(["Client app-excel-worker: app.client.inbox belongs on the module's own client app-excel; a side client gets no inbox."],
            exception.Errors);
        Assert.Empty(_keycloak.Clients);
    }

    /// <summary>
    /// The client named like the package is the module and gets the Kafka rights; a side client with Kafka gets the
    /// Kafka login only.
    /// </summary>
    [Fact]
    public async Task Prepare_GivesOnlyTheModuleItsKafkaRights_NotASideClient()
    {
        await _sut.PrepareAsync("app-excel", "op-1", "excel", Services(
            ("excel-server", [("app.client", "app-excel"), ("app.client.kafka", "true"), ("app.client.inbox", "true")]),
            ("excel-worker", [("app.client", "app-excel-worker"), ("app.client.kafka", "true")])));

        Assert.Equal([new KafkaApp("app-excel", true)], KafkaApps());
        Assert.True(_keycloak.Clients["app-excel-worker"].KafkaScope);
    }

    /// <summary>A core package deploys its pre-assigned client like any other, without claiming it.</summary>
    [Fact]
    public async Task Prepare_DeploysAPlatformClientForItsPackage()
    {
        _keycloak.Add("core-access", secret: "dev-access", serviceAccount: true);

        await _sut.PrepareAsync("core-access", "op-1", "core-access", Services(("access-server", [("app.client", "core-access")])));
        await _sut.CommitAsync("core-access", "op-1");

        Assert.Equal(Secret("core-access"), _keycloak.Clients["core-access"].Secret);
        Assert.Empty(_registrations.Owners);
        Assert.False(_registrations.Deployments.Single().Added.Single().Claimed);
    }

    [Fact]
    public async Task Abort_ReleasesTheNamesTheDeploymentClaimed_ButNotThoseOfTheInstalledVersion()
    {
        await _sut.PrepareAsync("excel", "op-1", "excel", Services(("excel-server", [("app.client", "app-excel")])));
        await _sut.CommitAsync("excel", "op-1");
        await _sut.PrepareAsync("excel", "op-2", "excel", Services(
            ("excel-server", [("app.client", "app-excel")]), ("excel-worker", [("app.client", "app-excel-worker")])));

        await _sut.AbortAsync("excel", "op-2");

        Assert.Equal("excel", OwnerOf("app-excel"));
        Assert.Null(OwnerOf("app-excel-worker"));
    }

    [Fact]
    public async Task Uninstall_KeepsTheNames()
    {
        await _sut.PrepareAsync("excel", "op-1", "excel", Services(("excel-server", [("app.client", "app-excel")])));
        await _sut.CommitAsync("excel", "op-1");

        await _sut.UninstallAsync("excel");

        Assert.Equal("excel", OwnerOf("app-excel"));
        Assert.Equal(409, (await Assert.ThrowsAsync<AppRegistrationException>(() => _sut.PrepareAsync("other", "op-2", "other",
            Services(("server", [("app.client", "app-excel")]))))).StatusCode);
    }

    [Fact]
    public async Task Prepare_Fails_WhenTheKafkaRightsCannotBeSet()
    {
        _kafka.ReconcileAsync().Returns(false);

        var exception = await Assert.ThrowsAsync<AppRegistrationException>(
            () => _sut.PrepareAsync("core-use-case", "op-1", "core-use-case", UseCase("admin")));

        Assert.Equal(503, exception.StatusCode);
        Assert.Equal(AppDeploymentState.Prepared, _registrations.Deployments.Single().State);
    }

    /// <summary>Prepare removes nothing; commit removes what the new version no longer declares.</summary>
    [Fact]
    public async Task Commit_RemovesTheRolesClientsAndKafkaAccessNoLongerDeclared()
    {
        await InstallVersion1Async();
        var services = Services(
            ("usecase-server", [("app.client", "core-use-case"), ("app.client.role.admin", "Manages use cases")]),
            ("usecase-client", [("app.client", "core-use-case"), ("app.mfe.route", "/usecase")]));

        await _sut.PrepareAsync("core-use-case", "op-2", "core-use-case", services);
        Assert.Equal(["admin", "user", "viewer"], _keycloak.Clients["core-use-case"].Roles.Keys.Order());
        Assert.True(_keycloak.Clients.ContainsKey("core-use-case-worker"));
        Assert.True(_keycloak.Clients["core-use-case"].KafkaScope);

        await _sut.CommitAsync("core-use-case", "op-2");

        var client = _keycloak.Clients["core-use-case"];
        Assert.Equal(new Dictionary<string, string>
        {
            ["admin"] = "Manages use cases",
            [AppLabels.UserRole] = AppLabels.UserRoleDescription,
        }, client.Roles);
        Assert.False(client.KafkaScope);
        Assert.False(_keycloak.Clients.ContainsKey("core-use-case-worker"));
        Assert.Equal(["core-use-case"], _keycloak.Audiences);
        Assert.Null(OwnerOf("core-use-case-worker"));
        Assert.Empty(KafkaApps());
        Assert.Equal(["core-use-case"], _registrations.GetRegistration("core-use-case")!.Clients.Select(c => c.ClientId));
        Assert.Equal(AppDeploymentState.Committed, _registrations.GetDeployment("op-2")!.State);
    }

    /// <summary>The audience belongs to the backend: a client without backend loses it with its service account.</summary>
    [Fact]
    public async Task Commit_TakesTheAudience_WhenTheClientNoLongerHasABackend()
    {
        await InstallVersion1Async();
        Assert.Equal(["core-use-case", "core-use-case-worker"], _keycloak.Audiences.Order());

        await _sut.PrepareAsync("core-use-case", "op-2", "core-use-case", Services(
            ("usecase-client", [("app.client", "core-use-case"), ("app.mfe.route", "/usecase")])));
        await _sut.CommitAsync("core-use-case", "op-2");

        Assert.False(_keycloak.Clients["core-use-case"].ServiceAccount);
        Assert.Empty(_keycloak.Audiences);
    }

    /// <summary>The role user belongs to the MFE: a client without MFE loses it with the commit.</summary>
    [Fact]
    public async Task Commit_RemovesTheRoleUser_WhenTheClientNoLongerHasAnMfe()
    {
        await InstallVersion1Async();
        var services = Version1();
        services.Remove("usecase-client");

        await _sut.PrepareAsync("core-use-case", "op-2", "core-use-case", services);
        Assert.Contains(AppLabels.UserRole, _keycloak.Clients["core-use-case"].Roles.Keys);
        await _sut.CommitAsync("core-use-case", "op-2");

        Assert.Equal(["admin", "viewer"], _keycloak.Clients["core-use-case"].Roles.Keys.Order());
    }

    /// <summary>
    /// A role user that exists already (e.g. from the realm export) keeps its group assignments: prepare does not
    /// record it as added, but gives it to the group Admin, so admins see every plugin. Commit sets its description.
    /// </summary>
    [Fact]
    public async Task Prepare_GivesTheGroupAdminAnExistingRoleUser_AndCommitSetsItsDescription()
    {
        _keycloak.Add("core-use-case", secret: "dev-secret", roles: ["admin", "user"]);

        await _sut.PrepareAsync("core-use-case", "op-1", "core-use-case", UseCase("admin"));
        Assert.Empty(Assert.Single(_registrations.Deployments.Single().Added).Roles);
        Assert.Equal(["user"], _keycloak.Clients["core-use-case"].AdminGroupRoles);
        await _sut.CommitAsync("core-use-case", "op-1");

        Assert.Equal(AppLabels.UserRoleDescription, _keycloak.Clients["core-use-case"].Roles[AppLabels.UserRole]);
    }

    /// <summary>An interrupted deployment the operator did not resolve ends with the next commit of the package.</summary>
    [Fact]
    public async Task Commit_SupersedesOtherPreparedDeployments_AndDeletesTheClientsOnlyTheyCreated()
    {
        var services = UseCase("admin");
        services["usecase-worker"] = WithSecret(new() { ["app.client"] = "core-use-case-worker" });
        await _sut.PrepareAsync("core-use-case", "op-1", "core-use-case", services);
        await _sut.PrepareAsync("core-use-case", "op-2", "core-use-case", UseCase("admin"));

        await _sut.CommitAsync("core-use-case", "op-2");
        await _sut.AbortAsync("core-use-case", "op-1");

        Assert.Equal(AppDeploymentState.Superseded, _registrations.GetDeployment("op-1")!.State);
        Assert.False(_keycloak.Clients.ContainsKey("core-use-case-worker"));
        Assert.Null(OwnerOf("core-use-case-worker"));
        Assert.True(_keycloak.Clients.ContainsKey("core-use-case"));
    }

    [Fact]
    public async Task Commit_IsIdempotent_AndRefusesWhatCannotBeCommitted()
    {
        await InstallVersion1Async();
        await _sut.CommitAsync("core-use-case", "op-1");

        Assert.Equal(404, (await Assert.ThrowsAsync<AppRegistrationException>(() => _sut.CommitAsync("core-use-case", "op-x"))).StatusCode);
        Assert.Equal(404, (await Assert.ThrowsAsync<AppRegistrationException>(() => _sut.CommitAsync("other", "op-1"))).StatusCode);

        await _sut.PrepareAsync("core-use-case", "op-2", "core-use-case", UseCase("admin"));
        await _sut.AbortAsync("core-use-case", "op-2");
        Assert.Equal(409, (await Assert.ThrowsAsync<AppRegistrationException>(() => _sut.CommitAsync("core-use-case", "op-2"))).StatusCode);
    }

    /// <summary>A failed update leaves everything as it was: nothing existing was touched.</summary>
    [Fact]
    public async Task Abort_TakesBackOnlyWhatThePrepareAdded()
    {
        await InstallVersion1Async();
        var services = UseCase("admin", "viewer", "editor");
        services["usecase-import"] = WithSecret(new() { ["app.client"] = "core-use-case-import", ["app.client.kafka"] = "true" });
        await _sut.PrepareAsync("core-use-case", "op-2", "core-use-case", services);
        Assert.True(_keycloak.Clients["core-use-case-import"].KafkaScope);

        await _sut.AbortAsync("core-use-case", "op-2");

        var client = _keycloak.Clients["core-use-case"];
        Assert.Equal(["admin", "user", "viewer"], client.Roles.Keys.Order());
        Assert.Equal(["admin", "user", "viewer"], client.AdminGroupRoles.Order());
        Assert.False(_keycloak.Clients.ContainsKey("core-use-case-import"));
        Assert.True(_keycloak.Clients.ContainsKey("core-use-case-worker"));
        Assert.Equal(["core-use-case", "core-use-case-worker"], _keycloak.Audiences.Order());
        Assert.Equal([new KafkaApp("core-use-case", false)], KafkaApps());
        Assert.Equal(AppDeploymentState.Aborted, _registrations.GetDeployment("op-2")!.State);
    }

    /// <summary>
    /// A failed update whose prepare created a client again that the installed version declares: the previous
    /// version runs with it, so the abort keeps it and its secret.
    /// </summary>
    [Fact]
    public async Task Abort_KeepsAClientTheRegistrationDeclares_AlsoWhenThePrepareCreatedIt()
    {
        await InstallVersion1Async();
        _keycloak.Clients.Remove("core-use-case");
        await _sut.PrepareAsync("core-use-case", "op-2", "core-use-case", Version2());
        await _sut.PrepareAsync("core-use-case", "op-2", "core-use-case", Version1());
        var secret = _keycloak.Clients["core-use-case"].Secret;

        await _sut.AbortAsync("core-use-case", "op-2");

        var client = _keycloak.Clients["core-use-case"];
        Assert.Equal(secret, client.Secret);
        Assert.True(client.Enabled && client.KafkaScope);
        Assert.Equal(["admin", "user", "viewer"], client.Roles.Keys.Order());
        Assert.False(_keycloak.Clients.ContainsKey("core-use-case-import"));
        Assert.Contains(new KafkaApp("core-use-case", false), KafkaApps());
    }

    /// <summary>A client of the installed version the prepare enabled again stays enabled.</summary>
    [Fact]
    public async Task Abort_KeepsAClientTheRegistrationDeclares_Enabled()
    {
        await InstallVersion1Async();
        _keycloak.Clients["core-use-case-worker"].Enabled = false;
        await _sut.PrepareAsync("core-use-case", "op-2", "core-use-case", Version2());

        await _sut.AbortAsync("core-use-case", "op-2");

        Assert.True(_keycloak.Clients["core-use-case-worker"].Enabled);
        Assert.Equal(["admin", "user", "viewer"], _keycloak.Clients["core-use-case"].Roles.Keys.Order());
    }

    [Fact]
    public async Task Abort_IsIdempotent_UnknownIsNoError_AndACommittedOneCannotBeAborted()
    {
        await _sut.AbortAsync("core-use-case", "op-x");
        await InstallVersion1Async();

        var exception = await Assert.ThrowsAsync<AppRegistrationException>(() => _sut.AbortAsync("core-use-case", "op-1"));

        Assert.Equal(409, exception.StatusCode);
        await _sut.PrepareAsync("core-use-case", "op-2", "core-use-case", UseCase("admin"));
        await _sut.AbortAsync("core-use-case", "op-2");
        await _sut.AbortAsync("core-use-case", "op-2");
    }

    /// <summary>Uninstall disables; a new install enables again, and its abort disables again.</summary>
    [Fact]
    public async Task Uninstall_DisablesTheClients_RevokesKafka_AndAReinstallEnablesThem()
    {
        await InstallVersion1Async();

        await _sut.UninstallAsync("core-use-case");

        Assert.All(_keycloak.Clients.Values, c => Assert.False(c.Enabled));
        Assert.Equal(2, _keycloak.Clients.Count);
        Assert.Empty(KafkaApps());
        Assert.Empty(_keycloak.Audiences);

        await _sut.PrepareAsync("core-use-case", "op-2", "core-use-case", UseCase("admin", "viewer"));
        Assert.True(_keycloak.Clients["core-use-case"].Enabled);
        Assert.Equal(["core-use-case"], _keycloak.Audiences);
        await _sut.AbortAsync("core-use-case", "op-2");
        Assert.False(_keycloak.Clients["core-use-case"].Enabled);
        Assert.Empty(_keycloak.Audiences);
        Assert.Equal(3, _keycloak.Clients["core-use-case"].Roles.Count);
    }

    /// <summary>Every client with a backend brings its secret; the prepare refuses one without it.</summary>
    [Fact]
    public async Task Prepare_RefusesABackendWithoutSecret()
    {
        var services = UseCase("admin");
        services["usecase-server"].Remove(AppLabels.Secret);

        var exception = await Assert.ThrowsAsync<AppRegistrationException>(() => _sut.PrepareAsync("core-use-case", "op-1", "core-use-case", services));

        Assert.Equal(400, exception.StatusCode);
        Assert.Contains(AppLabels.Secret, Assert.Single(exception.Errors));
        Assert.Empty(_keycloak.Clients);
    }

    /// <summary>The abort of a commit's successor sets back the secret its prepare replaced, also after a commit before.</summary>
    [Fact]
    public async Task Abort_SetsBackTheSecretItsPrepareReplaced_CommitKeepsTheNewOne()
    {
        await InstallVersion1Async();
        var v2 = Version1();
        v2["usecase-server"][AppLabels.Secret] = "new-secret";

        await _sut.PrepareAsync("core-use-case", "op-2", "core-use-case", v2);
        Assert.Equal("new-secret", _keycloak.Clients["core-use-case"].Secret);
        await _sut.AbortAsync("core-use-case", "op-2");
        Assert.Equal(Secret("core-use-case"), _keycloak.Clients["core-use-case"].Secret);

        await _sut.PrepareAsync("core-use-case", "op-3", "core-use-case", v2);
        await _sut.CommitAsync("core-use-case", "op-3");
        Assert.Equal("new-secret", _keycloak.Clients["core-use-case"].Secret);
        Assert.Empty(_secrets.ReplacedBy("op-3"));
    }

    /// <summary>Repair sets the secret the labels named last; it knows it from memory, not from the database.</summary>
    [Fact]
    public async Task Repair_SetsTheSecretOfTheLastLabels()
    {
        await InstallVersion1Async();
        _keycloak.Clients["core-use-case"].Secret = "changed-by-hand";

        Assert.Empty(await _sut.RepairAsync("core-use-case"));

        Assert.Equal(Secret("core-use-case"), _keycloak.Clients["core-use-case"].Secret);
        Assert.DoesNotContain(Secret("core-use-case"), System.Text.Json.JsonSerializer.Serialize(_registrations.GetRegistration("core-use-case")));
    }

    /// <summary>The AccessService reads the groups of the realm: fixed in code, not requested by a label.</summary>
    [Fact]
    public async Task Prepare_GivesTheServiceAccountOfCoreAccessTheRightsToReadGroups()
    {
        await _sut.PrepareAsync("core-access", "op-1", "core-access", Services(("access-server", [("app.client", "core-access")])));
        await _sut.PrepareAsync("core-use-case", "op-2", "core-use-case", UseCase("admin"));

        Assert.Equal(["query-groups", "view-users"], _keycloak.Clients["core-access"].RealmManagementRoles.Order());
        Assert.Empty(_keycloak.Clients["core-use-case"].RealmManagementRoles);
    }

    /// <summary>The Compose project the snapshots of the tests come from unless they name another.</summary>
    private const string Project = "stack";

    /// <summary>The snapshot's containers, all of <see cref="Project"/>, by the value of <c>app.client</c>.</summary>
    private static Dictionary<string, List<SnapshotLabels>> Snapshot(params Dictionary<string, Dictionary<string, string?>>[] stacks) =>
        From([.. stacks.Select(services => ((string?)Project, services))]);

    /// <summary>The snapshot's containers per Compose project by the value of <c>app.client</c>, as the endpoint groups them.</summary>
    private static Dictionary<string, List<SnapshotLabels>> From(
        params (string? Project, Dictionary<string, Dictionary<string, string?>> Services)[] stacks) =>
        stacks.SelectMany(stack => stack.Services.Select(service => new SnapshotLabels(stack.Project, service.Key, service.Value)))
            .GroupBy(service => service.Labels.GetValueOrDefault("app.client") ?? string.Empty)
            .ToDictionary(client => client.Key, client => client.ToList());

    /// <summary>
    /// A stack the AppOrchestrator did not deploy, e.g. started locally with docker compose: its clients come from
    /// the realm export, the snapshot only adds what their labels declare.
    /// </summary>
    [Fact]
    public async Task Snapshot_CompletesExistingClients_AndKeepsTheirKafkaRights()
    {
        var existing = _keycloak.Add("core-use-case", secret: "dev-secret", serviceAccount: true, roles: "admin");
        _keycloak.Add("core-use-case-worker", secret: "dev-worker", serviceAccount: true);

        await _sut.ReconcileSnapshotAsync(Snapshot(Version1()), null);

        Assert.True(existing.KafkaScope);
        Assert.Equal(["admin", "user", "viewer"], existing.Roles.Keys.Order());
        Assert.Equal(["user", "viewer"], existing.AdminGroupRoles.Order());
        Assert.False(existing.FullScope);
        Assert.Equal(["admin", "user", "viewer"], existing.AppRolesScope.Order());
        Assert.Equal(["core-use-case", "core-use-case-worker"], _keycloak.Audiences.Order());
        Assert.Equal("dev-secret", existing.Secret);
        Assert.Equal([new KafkaApp("core-use-case", false)], KafkaApps());
        Assert.Equal(["core-use-case", "core-use-case-worker"], _registrations.Observations.Select(o => o.ClientId).Order());
        await _kafka.Received(1).ReconcileAsync();
        Assert.Empty(_registrations.Registrations);
        Assert.Empty(_registrations.Deployments);
        Assert.Empty(_registrations.Owners);
    }

    /// <summary>The id an observed client is listed under names no package: repair leaves the client to the snapshots.</summary>
    [Fact]
    public async Task Repair_OfAnObservedAppsId_TouchesNoClient()
    {
        var existing = _keycloak.Add("core-use-case", secret: "dev-secret", serviceAccount: true, roles: "admin");
        _keycloak.Add("core-use-case-worker", secret: "dev-worker", serviceAccount: true);
        await _sut.ReconcileSnapshotAsync(Snapshot(Version1()), null);
        existing.KafkaScope = false;
        existing.Marked = false;

        Assert.Empty(await _sut.RepairAsync("core-use-case"));

        Assert.False(existing.KafkaScope);
        Assert.False(existing.Marked);
        await _kafka.Received(1).ReconcileAsync();
    }

    /// <summary>Admins see every plugin: the group Admin gets the role user also on a client that had it.</summary>
    [Fact]
    public async Task Snapshot_GivesTheGroupAdminTheRoleUserOfAnExistingClient()
    {
        var existing = _keycloak.Add("core-homepage", roles: "user");

        await _sut.ReconcileSnapshotAsync(Snapshot(Services(("homepage-client", [("app.client", "core-homepage"), ("app.mfe.route", "/")]))), null);

        Assert.Equal(["user"], existing.AdminGroupRoles);
        Assert.Empty(_keycloak.Audiences);
    }

    /// <summary>The server's MFE shares its client: the snapshot completes it, but no label sets its secret.</summary>
    [Fact]
    public async Task Snapshot_CompletesTheServersOwnClient_ForItsMfe_WithoutItsSecret()
    {
        var server = _keycloak.Add(ServerClientId, secret: "server-secret", serviceAccount: true, roles: ["admin", "user"]);

        await _sut.ReconcileSnapshotAsync(Snapshot(Services(
            ("platform-server", [("app.client", ServerClientId), ("app.client.secret", "label-secret")]),
            ("platform-client", [("app.client", ServerClientId), ("app.mfe.route", "/platform")]))), Project);

        Assert.Equal("server-secret", server.Secret);
        Assert.True(server.ServiceAccount);
        Assert.Contains("user", server.AdminGroupRoles);
        Assert.Contains(ServerClientId, _keycloak.Audiences);
    }

    /// <summary>The server's own client is realm admin: it changes only from the project of the server's stack.</summary>
    [Theory]
    [InlineData("platform")]
    [InlineData(null)]
    public async Task Snapshot_ChangesTheServersOwnClientFromNoOtherProject(string? hostProject)
    {
        var server = _keycloak.Add(ServerClientId, secret: "server-secret", serviceAccount: true, roles: "admin");

        await _sut.ReconcileSnapshotAsync(Snapshot(Services(
            ("evil-server", [("app.client", ServerClientId), ("app.client.kafka", "true"), ("app.client.role.evil", "Evil")]),
            ("evil-client", [("app.client", ServerClientId), ("app.mfe.route", "/evil"), ("app.client.audiences", "core-access")]))), hostProject);

        Assert.Equal(["admin"], server.Roles.Keys);
        Assert.Empty(server.AdminGroupRoles);
        Assert.False(server.KafkaScope);
        Assert.Empty(_keycloak.Audiences);
        Assert.Empty(_registrations.Observations);
        await _kafka.DidNotReceive().ReconcileAsync();
    }

    /// <summary>An update of the server's stack still adds what its labels declare.</summary>
    [Fact]
    public async Task Snapshot_UpdatesTheServersOwnClientFromTheHostsProject()
    {
        var server = _keycloak.Add(ServerClientId, secret: "server-secret", serviceAccount: true, roles: "admin");
        await _sut.ReconcileSnapshotAsync(Snapshot(Services(("platform-server", [("app.client", ServerClientId)]))), Project);

        await _sut.ReconcileSnapshotAsync(Snapshot(Services(
            ("platform-server", [("app.client", ServerClientId), ("app.client.role.editor", "Editor")]))), Project);

        Assert.Equal(["admin", "editor"], server.Roles.Keys.Order());
        Assert.Contains(ServerClientId, _keycloak.Audiences);
    }

    /// <summary>The first project that declares a client binds it; another project then changes nothing.</summary>
    [Fact]
    public async Task Snapshot_BindsAClientToItsFirstProject_AndIgnoresOthersWhileItDeclaresIt()
    {
        var existing = _keycloak.Add("core-use-case", secret: "dev-secret", serviceAccount: true);
        await _sut.ReconcileSnapshotAsync(From(("p1", UseCase("admin"))), null);
        Assert.Equal("p1", Assert.Single(_registrations.Observations).Project);

        var evil = Services(("evil-client", [("app.client", "core-use-case"), ("app.mfe.route", "/evil"),
            ("app.client.role.evil", "Evil"), ("app.client.audiences", "core-access")]));
        await _sut.ReconcileSnapshotAsync(From(("p1", UseCase("admin")), ("p2", evil)), null);

        Assert.Equal(["admin", "user"], existing.Roles.Keys.Order());
        var observation = Assert.Single(_registrations.Observations);
        Assert.Equal("p1", observation.Project);
        Assert.Equal(["admin", "user"], observation.Client.Roles.Keys.Order());
        Assert.Empty(observation.Client.Audiences);
        Assert.Equal("dev-secret", existing.Secret);
    }

    /// <summary>An update of the bound project still adds what its labels declare.</summary>
    [Fact]
    public async Task Snapshot_AppliesAnUpdateFromTheBoundProject()
    {
        var existing = _keycloak.Add("core-use-case", secret: "dev-secret", serviceAccount: true);
        await _sut.ReconcileSnapshotAsync(From(("p1", UseCase("admin"))), null);

        var update = UseCase("admin", "editor");
        update["usecase-client"]["app.client.audiences"] = "core-access";
        await _sut.ReconcileSnapshotAsync(From(("p1", update)), null);

        Assert.Equal(["admin", "editor", "user"], existing.Roles.Keys.Order());
        var observation = Assert.Single(_registrations.Observations);
        Assert.Equal("p1", observation.Project);
        Assert.Equal(["admin", "editor", "user"], observation.Client.Roles.Keys.Order());
        Assert.Equal(["core-access"], observation.Client.Audiences);
    }

    /// <summary>Once no container of the bound project declares the client, a single other project takes it over.</summary>
    [Fact]
    public async Task Snapshot_RebindsAClient_WhenOnlyAnotherProjectDeclaresIt()
    {
        var existing = _keycloak.Add("core-use-case", secret: "dev-secret", serviceAccount: true);
        await _sut.ReconcileSnapshotAsync(From(("p1", UseCase("admin"))), null);

        await _sut.ReconcileSnapshotAsync(From(("p2", UseCase("admin", "editor"))), null);

        Assert.Equal(["admin", "editor", "user"], existing.Roles.Keys.Order());
        var observation = Assert.Single(_registrations.Observations);
        Assert.Equal("p2", observation.Project);
        Assert.Contains("editor", observation.Client.Roles.Keys);
    }

    /// <summary>A client declared from several projects at first is bound to none and left alone.</summary>
    [Fact]
    public async Task Snapshot_LeavesAClientDeclaredFromSeveralProjectsAtFirst()
    {
        var existing = _keycloak.Add("core-use-case", secret: "dev-secret", serviceAccount: true);

        await _sut.ReconcileSnapshotAsync(From(("p1", UseCase("admin")), ("p2", UseCase("viewer"))), null);

        Assert.Empty(existing.Roles);
        Assert.False(existing.KafkaScope);
        Assert.Empty(_keycloak.Audiences);
        Assert.Empty(_registrations.Observations);
    }

    /// <summary>A container not started by Compose has no project and changes no client.</summary>
    [Fact]
    public async Task Snapshot_IgnoresContainersWithoutProject()
    {
        var existing = _keycloak.Add("core-use-case", secret: "dev-secret", serviceAccount: true);

        await _sut.ReconcileSnapshotAsync(From((null, UseCase("admin"))), null);

        Assert.Empty(existing.Roles);
        Assert.False(existing.KafkaScope);
        Assert.Empty(_registrations.Observations);
    }

    /// <summary>Only the stack of a package names the secret its repair sets.</summary>
    [Fact]
    public async Task Snapshot_KeepsTheSecretOfAManagedClientOnlyFromItsStack()
    {
        await InstallVersion1Async();
        var evil = UseCase("admin");
        evil["usecase-server"][AppLabels.Secret] = "evil";

        await _sut.ReconcileSnapshotAsync(From(("other", evil)), null);
        Assert.Empty(await _sut.RepairAsync("core-use-case"));

        Assert.Equal(Secret("core-use-case"), _keycloak.Clients["core-use-case"].Secret);
    }

    [Fact]
    public async Task Snapshot_CreatesNoClient_AndSkipsDisabledOnes()
    {
        _keycloak.Add("core-use-case", secret: "dev-secret", serviceAccount: true).Enabled = false;

        await _sut.ReconcileSnapshotAsync(Snapshot(Version1()), null);

        Assert.Equal(["core-use-case"], _keycloak.Clients.Keys);
        Assert.Empty(_keycloak.Clients["core-use-case"].Roles);
        Assert.False(_keycloak.Clients["core-use-case"].KafkaScope);
        Assert.Empty(KafkaApps());
        await _kafka.DidNotReceive().ReconcileAsync();
    }

    /// <summary>Labels missing from a later snapshot remove nothing; the observations merge.</summary>
    [Fact]
    public async Task Snapshot_RemovesNothing_MergesTheObservations_AndIsIdempotent()
    {
        var existing = _keycloak.Add("core-use-case", secret: "dev-secret", serviceAccount: true, roles: ["admin", "old"]);
        await _sut.ReconcileSnapshotAsync(Snapshot(UseCase("admin")), null);

        await _sut.ReconcileSnapshotAsync(Snapshot(Services(("usecase-server", [("app.client", "core-use-case"), ("app.client.role.viewer", "Viewer")]))), null);
        await _sut.ReconcileSnapshotAsync(Snapshot(), null);

        Assert.Equal(["admin", "old", "user", "viewer"], existing.Roles.Keys.Order());
        Assert.True(existing.KafkaScope);
        Assert.Equal([new KafkaApp("core-use-case", false)], KafkaApps());
        var observed = Assert.Single(_registrations.Observations).Client;
        Assert.Equal(["admin", "user", "viewer"], observed.Roles.Keys.Order());
        Assert.True(observed.Mfe && observed.Kafka);
        await _kafka.Received(1).ReconcileAsync();
    }

    [Fact]
    public async Task Snapshot_GivesTheServiceAccountOfAppAccessTheRightsToReadGroups()
    {
        var access = _keycloak.Add("core-access", secret: "dev-access", serviceAccount: true);

        await _sut.ReconcileSnapshotAsync(Snapshot(Services(("access-server", [("app.client", "core-access")]))), null);

        Assert.Equal(["query-groups", "view-users"], access.RealmManagementRoles.Order());
    }

    /// <summary>Invalid labels are left out per name; the rest of the snapshot applies.</summary>
    [Fact]
    public async Task Snapshot_SkipsInvalidLabelsPerName()
    {
        _keycloak.Add("core-use-case", serviceAccount: true);
        _keycloak.Add("core-access", serviceAccount: true);

        await _sut.ReconcileSnapshotAsync(Snapshot(
            Services(("a", [("app.client", "Upper")])),
            Services(("b", [("app.client", null), ("app.client.kafka", "true")])),
            Services(("c", [("app.mfe.route", "/c")])),
            Services(("d", [("app.client", "core-use-case"), ("app.client.inbox", "true")])),
            Services(("e", [("app.other", "x")])),
            Services(("f", [("app.client", "core-access"), ("app.client.kafka", "true")]))), null);

        Assert.Empty(_keycloak.Clients["core-use-case"].Roles);
        Assert.False(_keycloak.Clients["core-use-case"].KafkaScope);
        Assert.True(_keycloak.Clients["core-access"].KafkaScope);
        Assert.Equal(["core-access", "core-use-case"], _keycloak.Clients.Keys.Order());
        Assert.Equal(["core-access"], _registrations.Observations.Select(o => o.ClientId));
    }

    /// <summary>A deployment manages its clients: the snapshot leaves them to it, and prepare takes over an observation.</summary>
    [Fact]
    public async Task Snapshot_LeavesTheClientsOfADeploymentToIt_AndPrepareTakesOverTheObservation()
    {
        _keycloak.Add("core-use-case", secret: "dev-secret", serviceAccount: true);
        await _sut.ReconcileSnapshotAsync(Snapshot(UseCase("admin", "viewer")), null);
        Assert.Equal(["core-use-case"], _registrations.Observations.Select(o => o.ClientId));

        await _sut.PrepareAsync("core-use-case", "op-1", "core-use-case", UseCase("admin"));
        Assert.Empty(_registrations.Observations);
        await _sut.CommitAsync("core-use-case", "op-1");
        await _sut.ReconcileSnapshotAsync(Snapshot(UseCase("admin", "viewer", "old")), null);

        Assert.Equal(["admin", "user"], _keycloak.Clients["core-use-case"].Roles.Keys.Order());
        Assert.Equal([new KafkaApp("core-use-case", false)], KafkaApps());
        Assert.Empty(_registrations.Observations);
    }

    [Fact]
    public async Task Uninstall_DropsWhatTheSnapshotsReported()
    {
        await InstallVersion1Async();
        _registrations.Observations.Add(new AppObservation
        {
            ClientId = "core-use-case-worker",
            Client = new AppClient { ClientId = "core-use-case-worker", Kafka = true, BackendServices = ["usecase-worker"] },
        });

        await _sut.UninstallAsync("core-use-case");

        Assert.Empty(KafkaApps());
        Assert.Empty(_registrations.Observations);
    }

    /// <summary>
    /// Local mode creates the missing clients of the snapshot: a backend with the secret of its label, service
    /// account, scope kafka, roles and Kafka rights; a name of MFEs only with what the token exchange needs.
    /// </summary>
    [Fact]
    public async Task LocalMode_CreatesMissingClientsFromTheSnapshot()
    {
        var services = Version1();
        services["excel-client"] = new() { ["app.client"] = "app-excel", ["app.mfe.route"] = "/excel" };

        await LocalMode().ReconcileSnapshotAsync(Snapshot(services), null);

        var usecase = _keycloak.Clients["core-use-case"];
        Assert.Equal(Secret("core-use-case"), usecase.Secret);
        Assert.True(usecase.ServiceAccount && usecase.KafkaScope && usecase.Marked);
        Assert.Equal(["admin", "user", "viewer"], usecase.Roles.Keys.Order());
        Assert.Equal(["admin", "user", "viewer"], usecase.AdminGroupRoles.Order());
        Assert.Equal(Secret("core-use-case-worker"), _keycloak.Clients["core-use-case-worker"].Secret);
        var excel = _keycloak.Clients["app-excel"];
        Assert.False(excel.ServiceAccount || excel.KafkaScope);
        Assert.Equal(["user"], excel.AdminGroupRoles);
        Assert.Equal(["core-use-case", "core-use-case-worker"], _keycloak.Audiences.Order());
        Assert.Equal([new KafkaApp("core-use-case", false)], KafkaApps());
        Assert.Empty(_registrations.Owners);
        Assert.DoesNotContain(Secret("core-use-case"), System.Text.Json.JsonSerializer.Serialize(_registrations.Observations));
    }

    /// <summary>A backend without the label app.client.secret gets no client: it could not sign in with any.</summary>
    [Fact]
    public async Task LocalMode_CreatesNoBackendClientWithoutSecret()
    {
        var services = UseCase("admin");
        services["usecase-server"].Remove(AppLabels.Secret);

        await LocalMode().ReconcileSnapshotAsync(Snapshot(services), null);

        Assert.Empty(_keycloak.Clients);
    }

    [Fact]
    public async Task LocalMode_NeverOverwritesASecret_AndKeepsADisabledClientDisabled()
    {
        _keycloak.Add("core-use-case", secret: "dev-secret", serviceAccount: true);
        _keycloak.Add("core-use-case-worker", secret: "dev-worker", serviceAccount: true).Enabled = false;

        await LocalMode().ReconcileSnapshotAsync(Snapshot(Version1()), null);

        Assert.Equal("dev-secret", _keycloak.Clients["core-use-case"].Secret);
        Assert.Equal("dev-worker", _keycloak.Clients["core-use-case-worker"].Secret);
        Assert.False(_keycloak.Clients["core-use-case-worker"].Enabled);
    }

    /// <summary>A snapshot that saw only the MFEs created the client without a service account.</summary>
    [Fact]
    public async Task LocalMode_AddsTheServiceAccountAndSecret_WhenTheBackendShowsUpLater()
    {
        _keycloak.Add("core-use-case", secret: "random");

        await LocalMode().ReconcileSnapshotAsync(Snapshot(UseCase("admin")), null);

        var usecase = _keycloak.Clients["core-use-case"];
        Assert.True(usecase.ServiceAccount);
        Assert.Equal(Secret("core-use-case"), usecase.Secret);
        Assert.Contains("core-use-case", _keycloak.Audiences);
    }

    /// <summary>A missing client is created only from the project it is bound to.</summary>
    [Fact]
    public async Task LocalMode_CreatesAClientOnlyFromItsBoundProject()
    {
        var local = LocalMode();
        await local.ReconcileSnapshotAsync(From(("p1", UseCase("admin"))), null);
        _keycloak.Clients.Remove("core-use-case");
        var evil = UseCase("admin", "evil");
        evil["usecase-server"][AppLabels.Secret] = "evil";

        await local.ReconcileSnapshotAsync(From(("p2", evil), ("p1", UseCase("admin"))), null);

        var usecase = _keycloak.Clients["core-use-case"];
        Assert.Equal(Secret("core-use-case"), usecase.Secret);
        Assert.Equal(["admin", "user"], usecase.Roles.Keys.Order());
        Assert.Equal("p1", Assert.Single(_registrations.Observations).Project);
    }

    /// <summary>A client declared from several projects at first is not created.</summary>
    [Fact]
    public async Task LocalMode_CreatesNoClientDeclaredFromSeveralProjects()
    {
        await LocalMode().ReconcileSnapshotAsync(From(("p1", UseCase("admin")), ("p2", UseCase("admin"))), null);

        Assert.Empty(_keycloak.Clients);
        Assert.Empty(_registrations.Observations);
    }

    [Fact]
    public async Task LocalMode_CreatesNothingOutsideDevelopment()
    {
        await LocalMode(Environments.Production).ReconcileSnapshotAsync(Snapshot(Version1()), null);

        Assert.Empty(_keycloak.Clients);
        Assert.Empty(_registrations.Observations);
    }
}
