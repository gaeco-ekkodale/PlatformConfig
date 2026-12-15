// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Text;
using FastEndpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Gaeco.PlatformConfig.Api.Core.Options;
using Gaeco.PlatformConfig.Api.Endpoints.Apps;
using Gaeco.PlatformConfig.Api.Services.Models;
using Gaeco.PlatformConfig.Api.Tests.Services.Models;
using Gaeco.PlatformConfig.Domain.Models;

namespace Gaeco.PlatformConfig.Api.Tests.Endpoints;

/// <summary>Local mode uploads a package's models as a deployment does; elsewhere the endpoint does not exist.</summary>
public sealed class PutLocalModelsTests : IDisposable
{
    private readonly FakeAppModels _repository = new();
    private readonly IModelServiceClient _services = Substitute.For<IModelServiceClient>();
    private readonly TestModelStore _store = new();
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    /// <summary>Per path the content of the last upload.</summary>
    private readonly Dictionary<string, string> _uploaded = [];

    public PutLocalModelsTests()
    {
        _services.CheckAsync(default, default!, default!, default!, default, default)
            .ReturnsForAnyArgs(new ModelCheck([], false, null));
        _services.UploadAsync(default, default!, default!, default!, default).ReturnsForAnyArgs(call =>
        {
            if (call.ArgAt<Stream>(2) is { } content)
                _uploaded[call.ArgAt<string>(1)] = new StreamReader(content).ReadToEnd();
            return Task.FromResult(Guid.NewGuid());
        });
    }

    public void Dispose() => _store.Dispose();

    private PutLocalModels Endpoint(bool localMode)
    {
        var environment = Substitute.For<IHostEnvironment>();
        environment.EnvironmentName.Returns(Environments.Development);
        var models = new AppModelService(_repository, _services, _store.Store, TimeProvider.System, NullLogger<AppModelService>.Instance);
        var apps = Microsoft.Extensions.Options.Options.Create(new AppsOptions { CreateMissingClients = localMode });

        const string boundary = "models";
        var body = new StringBuilder();
        foreach (var (field, fileName, content) in new[] { ("mont-aas.ttl", "mont-aas.ttl", "ttl"), ("file", "mont-aas.guideline", "{}") })
            body.Append($"--{boundary}\r\nContent-Disposition: form-data; name=\"{field}\"; filename=\"{fileName}\"\r\n"
                + $"Content-Type: application/octet-stream\r\n\r\n{content}\r\n");
        body.Append($"--{boundary}--\r\n");

        return Factory.Create<PutLocalModels>(context =>
        {
            context.Request.Method = HttpMethods.Put;
            context.Request.ContentType = $"multipart/form-data; boundary={boundary}";
            context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body.ToString()));
            context.Request.RouteValues["packageId"] = "aasx";
        }, models, _repository, _store.Store, apps, environment);
    }

    [Fact]
    public async Task LocalMode_ChecksAndCommitsTheFiles_WithThePackageAsOwner()
    {
        _repository.Models.Add(new AppModel { PackageId = "aasx", Path = "old.ttl", Hash = "h", UploadedHash = "h", ModelId = Guid.NewGuid() });
        var endpoint = Endpoint(localMode: true);

        await endpoint.HandleAsync(_ct);

        Assert.Equal(StatusCodes.Status200OK, endpoint.HttpContext.Response.StatusCode);
        Assert.Equal(
            [new LocalModelFile("mont-aas.guideline", "Guideline", "uploaded"), new LocalModelFile("mont-aas.ttl", "Ontology", "uploaded")],
            endpoint.Response.Files);
        Assert.Equal(["old.ttl"], endpoint.Response.Archived);
        await _services.Received(1).CheckAsync(AppModelKind.Ontology, "mont-aas.ttl", Arg.Any<Stream>(), "aasx", null, _ct);
        Assert.Equal("ttl", _uploaded["mont-aas.ttl"]);
        Assert.Equal("{}", _uploaded["mont-aas.guideline"]);
        await _services.ReceivedWithAnyArgs(1).ArchiveAsync(default, default, default);
        Assert.Empty(_repository.Files);
        Assert.Equal(new[] { _store.HashOf("{}"), _store.HashOf("ttl") }.Order(), _store.Hashes());
    }

    [Fact]
    public async Task OutsideLocalMode_Answers404_AndUploadsNothing()
    {
        var endpoint = Endpoint(localMode: false);

        await endpoint.HandleAsync(_ct);

        Assert.Equal(StatusCodes.Status404NotFound, endpoint.HttpContext.Response.StatusCode);
        await _services.DidNotReceiveWithAnyArgs().CheckAsync(default, default!, default!, default!, default, default);
        Assert.Empty(_repository.Models);
    }
}
