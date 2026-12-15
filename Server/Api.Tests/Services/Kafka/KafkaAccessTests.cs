// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Confluent.Kafka;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using Gaeco.PlatformConfig.Api.Core.Options;
using Gaeco.PlatformConfig.Api.Services.Interfaces.Kafka;
using Gaeco.PlatformConfig.Api.Services.Interfaces.Keycloak;
using Gaeco.PlatformConfig.Api.Services.Kafka;
using Gaeco.PlatformConfig.Domain.Models;
using Gaeco.PlatformConfig.Domain.Repositories;

namespace Gaeco.PlatformConfig.Api.Tests.Services.Kafka;

public class KafkaAccessTests
{
    private readonly IKeycloakClientManager _keycloak = Substitute.For<IKeycloakClientManager>();
    private readonly IKafkaAclManager _acls = Substitute.For<IKafkaAclManager>();
    private readonly IAppRegistrationRepository _registrations = Substitute.For<IAppRegistrationRepository>();
    private readonly IAppUseCaseRepository _useCases = Substitute.For<IAppUseCaseRepository>();
    private readonly KafkaAccessRequests _retries = new();
    private readonly ListLogger<KafkaAccess> _logger = new();
    private readonly KafkaAccess _sut;

    private static readonly Guid UseCase = Guid.Parse("11111111-1111-1111-1111-111111111111");

    public KafkaAccessTests()
    {
        _useCases.GetAssignments().Returns([]);
        _acls.IsEnabled.Returns(true);
        _keycloak.EnableKafkaLogin(Arg.Any<string>()).Returns(true);
        _registrations.GetRegistrations().Returns([
            Registration("core-access", Client("core-access", kafka: true, inbox: true)),
            Registration("core-use-case", Client("core-use-case")),
            Uninstalled(Registration("app-old", Client("app-old", kafka: true))),
        ]);
        _registrations.GetPreparedDeployments().Returns([
            Deployment("app-excel", Client("app-excel", kafka: true), Client("app-excel-worker", kafka: true, inbox: true)),
            Deployment("core-access", Client("core-access", kafka: true, inbox: false)),
        ]);
        _registrations.GetObservations().Returns([
            new AppObservation { ClientId = "app-local", Client = Client("app-local", kafka: true, inbox: true) },
            new AppObservation { ClientId = "app-local-ui", Client = Client("app-local-ui") },
            new AppObservation { ClientId = "app-local-worker", Client = Client("app-local-worker", kafka: true, inbox: true) },
            new AppObservation { ClientId = "app-excel-sync", Client = Client("app-excel-sync", kafka: true) },
        ]);
        _sut = new KafkaAccess(
            _keycloak,
            _acls,
            _registrations,
            _useCases,
            Options.Create(new KeycloakOptions { Host = "http://keycloak.test", Realm = "gaeco", ClientId = "platformconfig", ClientSecret = "secret", PluginHostClientId = "pluginhost" }),
            _retries,
            _logger);
    }

    private static AppClient Client(string clientId, bool kafka = false, bool inbox = false) =>
        new() { ClientId = clientId, Kafka = kafka, Inbox = inbox };

    private static AppRegistration Registration(string packageId, params AppClient[] clients) =>
        new() { PackageId = packageId, Stack = packageId, Clients = [.. clients] };

    private static AppRegistration Uninstalled(AppRegistration registration)
    {
        registration.Uninstalled = true;
        return registration;
    }

    private static AppDeployment Deployment(string packageId, params AppClient[] clients) =>
        new() { OperationId = Guid.NewGuid().ToString(), PackageId = packageId, Stack = packageId, Clients = [.. clients] };

    private async Task<IReadOnlyCollection<KafkaApp>> ReconciledApps()
    {
        IReadOnlyCollection<KafkaApp> apps = [];
        _acls.ReconcileAsync(Arg.Do<Func<IReadOnlyCollection<KafkaApp>>>(read => apps = read())).Returns(Task.CompletedTask);
        Assert.True(await _sut.ReconcileAsync());
        return apps;
    }

    /// <summary>
    /// The modules with Kafka of the installed packages, of the prepared deployments and those the snapshots
    /// reported; an inbox when one of them declares it. Uninstalled packages, clients without Kafka and side clients
    /// &lt;module&gt;-&lt;part&gt; get nothing.
    /// </summary>
    [Fact]
    public async Task Reconcile_HandsTheKafkaClientsOfTheRegistrationsDeploymentsAndSnapshotsToTheAclManager()
    {
        var apps = await ReconciledApps();

        Assert.Equal(
        [
            new KafkaApp("app-excel", Inbox: false),
            new KafkaApp("app-local", Inbox: true),
            new KafkaApp("core-access", Inbox: true),
        ], apps);
    }

    /// <summary>
    /// An assigned client gets its use cases; one without assignment none, the Instance Service too.
    /// </summary>
    [Fact]
    public async Task Reconcile_GivesEachAppItsUseCases()
    {
        _registrations.GetObservations().Returns([
            new AppObservation { ClientId = "app-local", Client = Client("app-local", kafka: true, inbox: true) },
            new AppObservation { ClientId = "core-instance", Client = Client("core-instance", kafka: true, inbox: true) },
        ]);
        _useCases.GetAssignments().Returns([
            new AppUseCaseAssignment { ClientId = "app-local", UseCaseIds = [UseCase] },
            new AppUseCaseAssignment { ClientId = "app-excel-worker", UseCaseIds = [UseCase] },
            new AppUseCaseAssignment { ClientId = "app-excel", All = true },
        ]);

        var useCases = (await ReconciledApps()).ToDictionary(app => app.ClientId, app => app.UseCases);

        Assert.Equal(UseCaseGrant.Of([UseCase]), useCases["app-local"]);
        Assert.Equal(UseCaseGrant.Everything, useCases["app-excel"]);
        Assert.Equal(UseCaseGrant.None, useCases["core-instance"]);
        Assert.Equal(UseCaseGrant.None, useCases["core-access"]);
        Assert.DoesNotContain("app-excel-worker", useCases.Keys);
    }

    [Fact]
    public async Task Reconcile_EnablesTheLoginOfThePlatformConfigServerFirst()
    {
        await ReconciledApps();

        Received.InOrder(() =>
        {
            _keycloak.EnableKafkaLogin("platformconfig");
            _acls.ReconcileAsync(Arg.Any<Func<IReadOnlyCollection<KafkaApp>>>());
        });
        await _keycloak.DidNotReceive().EnableKafkaLogin("core-access");
    }

    [Fact]
    public async Task Reconcile_ReportsIncomplete_WhenTheBrokerFails()
    {
        _acls.ReconcileAsync(Arg.Any<Func<IReadOnlyCollection<KafkaApp>>>()).Returns(Task.FromException(new InvalidOperationException("broker down")));

        Assert.False(await _sut.ReconcileAsync());
    }

    /// <summary>One warning for the failed reconciliation with the broker's reason, and a request to retry.</summary>
    [Fact]
    public async Task Reconcile_LogsAFailedReconciliationOnce_AndRequestsARetry()
    {
        _acls.ReconcileAsync(Arg.Any<Func<IReadOnlyCollection<KafkaApp>>>())
            .Returns(Task.FromException(new KafkaException(new Error(ErrorCode.Local_Transport, "1/1 brokers are down"))));

        Assert.False(await _sut.ReconcileAsync());

        var warning = Assert.Single(_logger.Entries, entry => entry.Level >= LogLevel.Warning);
        Assert.Contains("1/1 brokers are down", warning.Message);
        Assert.Null(warning.Exception);
        Assert.True(_retries.IsPending);
    }

    [Fact]
    public async Task Reconcile_RequestsNoRetry_WhenItSucceeds()
    {
        await ReconciledApps();

        Assert.False(_retries.IsPending);
        Assert.DoesNotContain(_logger.Entries, entry => entry.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task Reconcile_ReportsIncomplete_WhenThePlatformConfigServerCannotLogIn()
    {
        _keycloak.EnableKafkaLogin("platformconfig").Returns(false);

        Assert.False(await _sut.ReconcileAsync());
        await _acls.DidNotReceiveWithAnyArgs().ReconcileAsync(default!);
        Assert.True(_retries.IsPending);
    }

    [Fact]
    public async Task Reconcile_DoesNothing_WithoutABroker()
    {
        _acls.IsEnabled.Returns(false);

        Assert.True(await _sut.ReconcileAsync());

        await _keycloak.DidNotReceiveWithAnyArgs().EnableKafkaLogin(default!);
        await _acls.DidNotReceiveWithAnyArgs().ReconcileAsync(default!);
    }

    /// <summary>
    /// Of a package the client named like it is the module; an observed client is one unless it is named after a
    /// package or another observed client.
    /// </summary>
    [Fact]
    public void ModuleIds_AreThePackagesOwnClients_AndTheObservedClientsThatAreNoSideClients()
    {
        var modules = KafkaAccess.ModuleIds(
            [
                ("app-excel", [Client("app-excel"), Client("app-excel-worker")]),
                ("core-plugin-host", [Client("core-plugin-host-client"), Client("core-plugin-host-server")]),
            ],
            ["app-local", "app-local-worker", "app-excel-sync", "app-excelsior"]);

        Assert.Equal(["app-excel", "app-excelsior", "app-local"], modules.Order(StringComparer.Ordinal));
    }
}
