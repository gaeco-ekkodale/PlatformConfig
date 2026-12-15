// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Security.Claims;
using FastEndpoints;
using Gaeco.UseCase.Projection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using NSubstitute;
using Gaeco.PlatformConfig.Api.Core.Options;
using Gaeco.PlatformConfig.Api.Endpoints.Admin;
using Gaeco.PlatformConfig.Api.Services.Apps;
using Gaeco.PlatformConfig.Api.Services.Interfaces.Kafka;
using Gaeco.PlatformConfig.Domain.Models;
using Gaeco.PlatformConfig.Domain.Repositories;

namespace Gaeco.PlatformConfig.Api.Tests.Endpoints;

/// <summary>An admin assigns use cases to an app client; the Kafka rights follow before the answer.</summary>
public sealed class PutClientUseCasesTests
{
    private static readonly Guid Known = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Other = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private readonly List<AppUseCaseAssignment> _stored = [];
    private readonly IAppUseCaseRepository _repository = Substitute.For<IAppUseCaseRepository>();
    private readonly IUseCaseCatalog _catalog = Substitute.For<IUseCaseCatalog>();
    private readonly IKafkaAccess _kafka = Substitute.For<IKafkaAccess>();
    private readonly IAuthorizationService _authorization = Substitute.For<IAuthorizationService>();
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    public PutClientUseCasesTests()
    {
        _repository.GetAssignments().Returns(_ => _stored.ToList());
        _repository.GetAssignment(Arg.Any<string>()).Returns(call => _stored.FirstOrDefault(a => a.ClientId == call.Arg<string>()));
        _repository.When(r => r.AddAssignment(Arg.Any<AppUseCaseAssignment>())).Do(call => _stored.Add(call.Arg<AppUseCaseAssignment>()));
        _repository.When(r => r.RemoveAssignment(Arg.Any<AppUseCaseAssignment>())).Do(call => _stored.Remove(call.Arg<AppUseCaseAssignment>()));
        _catalog.GetUseCasesAsync(Arg.Any<IEnumerable<Guid>>(), Arg.Any<CancellationToken>()).Returns(call =>
            (IReadOnlyList<UseCaseInfo>)[.. call.Arg<IEnumerable<Guid>>().Where(id => id == Known).Select(id => new UseCaseInfo(id, "Sensors", null))]);
        _kafka.ReconcileAsync().Returns(true);
        _authorization.AuthorizeAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<object?>(), Arg.Any<string>()).Returns(AuthorizationResult.Failed());
    }

    private PutClientUseCases Endpoint(string clientId, bool localMode, ClaimsPrincipal? user = null)
    {
        var environment = Substitute.For<IHostEnvironment>();
        environment.EnvironmentName.Returns(Environments.Development);
        var apps = Microsoft.Extensions.Options.Options.Create(new AppsOptions { CreateMissingClients = localMode });
        var service = new UseCaseAssignmentService(_repository, _catalog, TimeProvider.System);
        return Factory.Create<PutClientUseCases>(context =>
        {
            context.Request.Method = HttpMethods.Put;
            context.Request.RouteValues["clientId"] = clientId;
            if (user is not null)
                context.User = user;
        }, service, _kafka, _authorization, apps, environment);
    }

    private static ClaimsPrincipal SignedIn() => new(new ClaimsIdentity([new Claim("sub", "user")], "Bearer"));

    [Fact]
    public async Task AnAdmin_AssignsUseCases_AndTheKafkaRightsAreSet()
    {
        _authorization.AuthorizeAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<object?>(), Arg.Any<string>()).Returns(AuthorizationResult.Success());
        var endpoint = Endpoint("app-iotmqtt", localMode: false, SignedIn());

        await endpoint.HandleAsync(new PutClientUseCasesRequest { UseCaseIds = [Known, Known] }, _ct);

        Assert.Equal(StatusCodes.Status200OK, endpoint.HttpContext.Response.StatusCode);
        var useCases = endpoint.Response.UseCases;
        Assert.Equal((false, true, false), (useCases.All, useCases.Assigned, useCases.Fixed));
        Assert.Equal([Known], useCases.UseCaseIds);
        Assert.True(endpoint.Response.KafkaRightsSet);
        Assert.Equal([Known], Assert.Single(_stored).UseCaseIds);
        await _kafka.Received(1).ReconcileAsync();
    }

    [Fact]
    public async Task All_ReplacesTheList()
    {
        _stored.Add(new AppUseCaseAssignment { ClientId = "app-iotmqtt", UseCaseIds = [Known] });
        var endpoint = Endpoint("app-iotmqtt", localMode: true);

        await endpoint.HandleAsync(new PutClientUseCasesRequest { All = true, UseCaseIds = [Other] }, _ct);

        var stored = Assert.Single(_stored);
        Assert.True(stored.All);
        Assert.Empty(stored.UseCaseIds);
        Assert.True(endpoint.Response.UseCases.All);
    }

    /// <summary>Neither all nor a use case removes the assignment: the client gets no use case.</summary>
    [Fact]
    public async Task NoUseCase_RemovesTheAssignment()
    {
        _authorization.AuthorizeAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<object?>(), Arg.Any<string>()).Returns(AuthorizationResult.Success());
        _stored.Add(new AppUseCaseAssignment { ClientId = "app-iotmqtt", UseCaseIds = [Known] });
        var endpoint = Endpoint("app-iotmqtt", localMode: false, SignedIn());

        await endpoint.HandleAsync(new PutClientUseCasesRequest(), _ct);

        Assert.Empty(_stored);
        Assert.Equal((false, false), (endpoint.Response.UseCases.All, endpoint.Response.UseCases.Assigned));
        Assert.Empty(endpoint.Response.UseCases.UseCaseIds);
    }

    [Theory]
    [InlineData("core-event-router")]
    [InlineData("iotmqtt")]
    [InlineData("app-graph")]
    public async Task NoAppClient_OrTheRouter_IsRefused(string clientId)
    {
        var endpoint = Endpoint(clientId, localMode: true);

        await endpoint.HandleAsync(new PutClientUseCasesRequest { All = true }, _ct);

        Assert.Equal(StatusCodes.Status400BadRequest, endpoint.HttpContext.Response.StatusCode);
        Assert.Empty(_stored);
        await _kafka.DidNotReceive().ReconcileAsync();
    }

    [Fact]
    public async Task AnUnknownUseCase_IsRefused()
    {
        var endpoint = Endpoint("app-iotmqtt", localMode: true);

        await endpoint.HandleAsync(new PutClientUseCasesRequest { UseCaseIds = [Known, Other] }, _ct);

        Assert.Equal(StatusCodes.Status400BadRequest, endpoint.HttpContext.Response.StatusCode);
        Assert.Contains(Other.ToString(), Assert.Single(endpoint.ValidationFailures).ErrorMessage);
        Assert.Empty(_stored);
    }

    [Fact]
    public void Validator_RefusesUseCaseIdsNull()
    {
        var validator = new PutClientUseCasesValidator();

        Assert.False(validator.Validate(new PutClientUseCasesRequest { UseCaseIds = null! }).IsValid);
        Assert.True(validator.Validate(new PutClientUseCasesRequest()).IsValid);
    }

    [Fact]
    public async Task OutsideLocalMode_WithoutToken_Answers401()
    {
        var endpoint = Endpoint("app-iotmqtt", localMode: false);

        await endpoint.HandleAsync(new PutClientUseCasesRequest { All = true }, _ct);

        Assert.Equal(StatusCodes.Status401Unauthorized, endpoint.HttpContext.Response.StatusCode);
        Assert.Empty(_stored);
    }

    [Fact]
    public async Task OutsideLocalMode_ANonAdmin_Gets403()
    {
        var endpoint = Endpoint("app-iotmqtt", localMode: false, SignedIn());

        await endpoint.HandleAsync(new PutClientUseCasesRequest { All = true }, _ct);

        Assert.Equal(StatusCodes.Status403Forbidden, endpoint.HttpContext.Response.StatusCode);
        Assert.Empty(_stored);
    }

    [Fact]
    public async Task InLocalMode_NoTokenIsNeeded()
    {
        var endpoint = Endpoint("app-iotmqtt", localMode: true);

        await endpoint.HandleAsync(new PutClientUseCasesRequest { UseCaseIds = [Known] }, _ct);

        Assert.Equal(StatusCodes.Status200OK, endpoint.HttpContext.Response.StatusCode);
        Assert.Single(_stored);
    }
}
