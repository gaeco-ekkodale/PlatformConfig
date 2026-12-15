// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Text.Json.Nodes;
using Gaeco.UseCase.Projection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Gaeco.PlatformConfig.Api.Core.Options;
using Gaeco.PlatformConfig.Api.Services.Apps;
using Gaeco.PlatformConfig.Api.Services.Interfaces.Apps;
using Gaeco.PlatformConfig.Api.Services.Interfaces.Kafka;
using Gaeco.PlatformConfig.Api.Services.Kafka;
using Gaeco.PlatformConfig.Api.Services.Models;
using Gaeco.PlatformConfig.Domain.Models;
using Gaeco.PlatformConfig.Domain.Repositories;

namespace Gaeco.PlatformConfig.Api.Tests.Services.Apps;

/// <summary>Each client started without the AppOrchestrator is an app of its own, next to the deployed packages.</summary>
public class AppStatusServiceTests
{
    private readonly FakeAppRegistrations _registrations = new();
    private readonly IAppModelRepository _models = Substitute.For<IAppModelRepository>();
    private readonly AppStatusService _sut;

    public AppStatusServiceTests()
    {
        var modelServices = Substitute.For<IModelServiceClient>();
        modelServices.ListAsync(Arg.Any<AppModelKind>(), Arg.Any<CancellationToken>()).Returns([]);
        var acls = Substitute.For<IKafkaAclManager>();
        acls.MissingAsync(Arg.Any<IReadOnlyCollection<KafkaApp>>()).Returns([]);
        var catalog = Substitute.For<IPluginCatalog>();
        catalog.Plugins().Returns(new JsonArray());
        var useCases = Substitute.For<IAppUseCaseRepository>();
        useCases.GetAssignments().Returns([]);
        var useCaseCatalog = Substitute.For<IUseCaseCatalog>();
        useCaseCatalog.GetUseCasesAsync(Arg.Any<CancellationToken>()).Returns([]);
        _models.GetModelInfos().Returns([]);
        _sut = new AppStatusService(_registrations, _models, Substitute.For<IAppRegistrationService>(),
            Substitute.For<IAppModelService>(), modelServices, new FakeKeycloak(),
            acls, catalog, useCases, useCaseCatalog, NullLogger<AppStatusService>.Instance);
    }

    private static AppClient Client(string clientId) => new() { ClientId = clientId };

    private void Observe(params string[] clientIds) =>
        _registrations.Observations.AddRange(clientIds.Select(id => new AppObservation { ClientId = id, Client = Client(id) }));

    private static AppModel Model(string packageId, string path) =>
        new() { PackageId = packageId, Path = path, Hash = "h", UploadedHash = "h", Kind = AppModelKind.Ontology };

    [Fact]
    public async Task EachObservedClient_IsItsOwnPackage_NamedAfterItsClientId()
    {
        Observe("app-excel", "core-use-case");

        var packages = (await _sut.GetAsync(CancellationToken.None)).Packages;

        Assert.Equal(["app-excel", "core-use-case"], packages.Select(p => p.PackageId));
        Assert.All(packages, p => Assert.Equal("observed", p.State));
        Assert.Equal(["app-excel"], packages[0].Clients.Select(c => c.ClientId));
    }

    [Fact]
    public async Task TheClientsOfTheHostAndTheOrchestrator_BelongToThePlatform()
    {
        Observe("core-platform-config", "app-orchestrator", "app-excel");

        var packages = (await _sut.GetAsync(CancellationToken.None)).Packages;

        Assert.Equal(
            [("app-excel", "observed"), ("app-orchestrator", "platform"), ("core-platform-config", "platform")],
            packages.Select(p => (p.PackageId, p.State)).OrderBy(p => p.PackageId));
    }

    [Fact]
    public async Task AnObservedClient_NamedLikeADeployedPackage_IsListedApart()
    {
        _registrations.Registrations.Add(new AppRegistration { PackageId = "app-excel", Stack = "excel", Clients = [Client("app-excel-ui")] });
        _registrations.Registrations.Add(new AppRegistration { PackageId = "app-old", Stack = "old", Uninstalled = true });
        _registrations.Deployments.Add(new AppDeployment { OperationId = "op", PackageId = "app-map", Stack = "map", State = AppDeploymentState.Prepared });
        Observe("app-excel", "app-old", "app-map", "app-mont");

        var packages = (await _sut.GetAsync(CancellationToken.None)).Packages;

        Assert.Equal(
            [("app-excel", "installed"), ("app-excel (observed)", "observed"), ("app-map", "prepared"),
                ("app-map (observed)", "observed"), ("app-mont", "observed"), ("app-old", "uninstalled"),
                ("app-old (observed)", "observed")],
            packages.Select(p => (p.PackageId, p.State)));
        Assert.Equal(["app-excel-ui"], packages.Single(p => p.PackageId == "app-excel").Clients.Select(c => c.ClientId));
        Assert.Equal(["app-excel"], packages.Single(p => p.PackageId == "app-excel (observed)").Clients.Select(c => c.ClientId));
    }

    [Fact]
    public async Task ModelsUploadedLocally_UnderTheClientId_AreListedWithTheObservedApp()
    {
        Observe("app-mont");
        _models.GetModelInfos().Returns([Model("app-mont", "mont.ttl"), Model("model-ifc", "ifc.ttl")]);

        var packages = (await _sut.GetAsync(CancellationToken.None)).Packages;

        Assert.Equal([("app-mont", "observed"), ("model-ifc", "uninstalled")], packages.Select(p => (p.PackageId, p.State)));
        Assert.Equal(["mont.ttl"], packages.Single(p => p.PackageId == "app-mont").Models.Select(m => m.Path));
    }
}
