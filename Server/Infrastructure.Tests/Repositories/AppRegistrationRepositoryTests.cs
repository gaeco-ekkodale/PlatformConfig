// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Microsoft.EntityFrameworkCore;
using Shouldly;
using Gaeco.PlatformConfig.Domain.Models;
using Gaeco.PlatformConfig.Infrastructure.Repositories;

namespace Gaeco.PlatformConfig.Infrastructure.Tests.Repositories;

public class AppRegistrationRepositoryTests
{
    private readonly DbContextOptions<PlatformConfigDbContext> _options = new DbContextOptionsBuilder<PlatformConfigDbContext>()
        .UseInMemoryDatabase($"platformconfig-tests-{Guid.NewGuid()}")
        .Options;

    private static AppDeployment Deployment(string operationId, AppDeploymentState state = AppDeploymentState.Prepared) => new()
    {
        OperationId = operationId,
        PackageId = "usecase",
        Stack = "usecase",
        State = state,
        Clients =
        [
            new AppClient
            {
                ClientId = "app-usecase",
                BackendServices = ["usecase-server"],
                Mfe = true,
                Kafka = true,
                Roles = new Dictionary<string, string> { ["admin"] = "Manages use cases" },
            },
        ],
    };

    [Fact]
    public void Deployments_KeepTheirClients_AndWhatTheyAdded_AcrossContexts()
    {
        using (var db = new PlatformConfigDbContext(_options))
        {
            var sut = new AppRegistrationRepository(db);
            sut.AddDeployment(Deployment("op-1"));
            sut.Save();
        }

        using (var db = new PlatformConfigDbContext(_options))
        {
            var sut = new AppRegistrationRepository(db);
            var deployment = sut.GetDeployment("op-1").ShouldNotBeNull();
            // Changed in place, as the registration does while it records its additions.
            deployment.Added.Add(new AppClientAdditions { ClientId = "app-usecase", Created = true, Roles = ["admin"] });
            sut.Save();
        }

        using (var db = new PlatformConfigDbContext(_options))
        {
            var deployment = new AppRegistrationRepository(db).GetDeployment("op-1").ShouldNotBeNull();
            var client = deployment.Clients.ShouldHaveSingleItem();
            client.HasBackend.ShouldBeTrue();
            client.Roles["admin"].ShouldBe("Manages use cases");
            var added = deployment.Added.ShouldHaveSingleItem();
            added.Created.ShouldBeTrue();
            added.Roles.ShouldBe(["admin"]);
        }
    }

    [Fact]
    public void GetPreparedDeployments_ReturnsOnlyThoseNeitherCommittedNorAborted()
    {
        using var db = new PlatformConfigDbContext(_options);
        var sut = new AppRegistrationRepository(db);
        sut.AddDeployment(Deployment("op-1", AppDeploymentState.Committed));
        sut.AddDeployment(Deployment("op-2"));
        sut.AddDeployment(Deployment("op-3", AppDeploymentState.Aborted));
        sut.AddDeployment(Deployment("op-4", AppDeploymentState.Superseded));
        sut.Save();

        sut.GetPreparedDeployments().Select(d => d.OperationId).ShouldBe(["op-2"]);
    }

    [Fact]
    public void Registrations_AreStoredPerPackage()
    {
        using var db = new PlatformConfigDbContext(_options);
        var sut = new AppRegistrationRepository(db);
        sut.AddRegistration(new AppRegistration { PackageId = "usecase", Stack = "usecase", Clients = Deployment("op").Clients });
        sut.Save();

        sut.GetRegistration("usecase").ShouldNotBeNull().Clients.ShouldHaveSingleItem().ClientId.ShouldBe("app-usecase");
        sut.GetRegistration("excel").ShouldBeNull();
        sut.GetRegistrations().ShouldHaveSingleItem();
    }

    [Fact]
    public void Observations_KeepTheirClientAcrossContexts_AndCanBeRemoved()
    {
        using (var db = new PlatformConfigDbContext(_options))
        {
            var sut = new AppRegistrationRepository(db);
            var client = Deployment("op").Clients.Single();
            sut.AddObservation(new AppObservation { ClientId = client.ClientId, Client = client });
            sut.AddObservation(new AppObservation { ClientId = "app-excel", Client = new AppClient { ClientId = "app-excel" } });
            sut.Save();
        }

        using (var db = new PlatformConfigDbContext(_options))
        {
            var sut = new AppRegistrationRepository(db);
            var observation = sut.GetObservation("app-usecase").ShouldNotBeNull();
            // Replaced whole, as the snapshot does when it merges.
            observation.Client = new AppClient { ClientId = "app-usecase", Kafka = true, Inbox = true };
            sut.RemoveObservations(["app-excel", "app-unknown"]);
            sut.Save();
        }

        using (var db = new PlatformConfigDbContext(_options))
        {
            var sut = new AppRegistrationRepository(db);
            sut.GetObservations().ShouldHaveSingleItem().ClientId.ShouldBe("app-usecase");
            sut.GetObservation("app-usecase").ShouldNotBeNull().Client.Inbox.ShouldBeTrue();
        }
    }

    [Fact]
    public void Owners_ArePerClient_AndFoundPerPackage()
    {
        using (var db = new PlatformConfigDbContext(_options))
        {
            var sut = new AppRegistrationRepository(db);
            sut.AddOwner(new AppClientOwner { ClientId = "app-excel", PackageId = "excel" });
            sut.AddOwner(new AppClientOwner { ClientId = "app-excel-worker", PackageId = "excel" });
            sut.AddOwner(new AppClientOwner { ClientId = "app-map", PackageId = "map" });
            sut.Save();
        }

        using (var db = new PlatformConfigDbContext(_options))
        {
            var sut = new AppRegistrationRepository(db);
            sut.GetOwner("app-map").ShouldNotBeNull().PackageId.ShouldBe("map");
            sut.GetOwner("app-unknown").ShouldBeNull();
            sut.GetOwners("excel").Select(o => o.ClientId).Order().ShouldBe(["app-excel", "app-excel-worker"]);
            sut.RemoveOwner(sut.GetOwner("app-excel-worker")!);
            sut.Save();
        }

        using (var db = new PlatformConfigDbContext(_options))
            new AppRegistrationRepository(db).GetOwners("excel").ShouldHaveSingleItem().ClientId.ShouldBe("app-excel");
    }
}
