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
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Gaeco.PlatformConfig.Api.Endpoints.Apps;
using Gaeco.PlatformConfig.Api.Services.Interfaces.Apps;
using Gaeco.PlatformConfig.Api.Services.Models;
using Gaeco.PlatformConfig.Api.Tests.Services.Models;
using Gaeco.PlatformConfig.Domain.Models;

namespace Gaeco.PlatformConfig.Api.Tests.Endpoints;

/// <summary>
/// The prepare is multipart/form-data: the field request with stack and labels, one file per model with its path
/// percent-encoded as field name. The models go to the store and stay there for the commit.
/// </summary>
public sealed class PrepareAppDeploymentTests : IDisposable
{
    private const string Request = """{ "stack": "orch-prod-aasx", "services": { "aasx-server": { "app.client": "" } } }""";

    private readonly FakeAppModels _repository = new();
    private readonly IModelServiceClient _services = Substitute.For<IModelServiceClient>();
    private readonly IAppRegistrationService _registrations = Substitute.For<IAppRegistrationService>();
    private readonly TestModelStore _store = new();
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    /// <summary>Per path the content the check received.</summary>
    private readonly Dictionary<string, string> _checked = [];

    public PrepareAppDeploymentTests()
    {
        _services.CheckAsync(default, default!, default!, default!, default, default).ReturnsForAnyArgs(call =>
        {
            if (call.ArgAt<Stream>(2) is { } content)
                _checked[call.ArgAt<string>(1)] = new StreamReader(content).ReadToEnd();
            return new ModelCheck([], false, null);
        });
        _registrations.PrepareAsync(default!, default!, default!, default!).ReturnsForAnyArgs(
            new Dictionary<string, Dictionary<string, string>>());
    }

    public void Dispose() => _store.Dispose();

    /// <summary>The endpoint with a form built as the AppOrchestrator builds it.</summary>
    /// <param name="sections">The field <c>request</c> without file name; per model its path, as file name its name.</param>
    private PrepareAppDeployment Endpoint(params (string Field, string? FileName, string Content)[] sections)
    {
        var models = new AppModelService(_repository, _services, _store.Store, TimeProvider.System, NullLogger<AppModelService>.Instance);
        using var form = new MultipartFormDataContent();
        foreach (var (field, fileName, content) in sections)
        {
            if (fileName is null)
            {
                form.Add(new StringContent(content, Encoding.UTF8, "application/json"), field);
                continue;
            }
            var file = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(content)));
            file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
            file.Headers.ContentDisposition = new System.Net.Http.Headers.ContentDispositionHeaderValue("form-data")
            {
                Name = $"\"{Uri.EscapeDataString(field)}\"",
                FileName = $"\"{Uri.EscapeDataString(fileName)}\"",
            };
            form.Add(file);
        }
        var body = form.ReadAsByteArrayAsync(_ct).GetAwaiter().GetResult();
        var contentType = form.Headers.ContentType!.ToString();

        return Factory.Create<PrepareAppDeployment>(context =>
        {
            context.Request.Method = HttpMethods.Put;
            context.Request.ContentType = contentType;
            context.Request.Body = new MemoryStream(body);
            context.Request.RouteValues["packageId"] = "aasx";
            context.Request.RouteValues["operationId"] = "op-1";
        }, _registrations, models, _store.Store);
    }

    [Fact]
    public async Task StoresTheModels_ChecksThem_AndKeepsThemForTheCommit()
    {
        var endpoint = Endpoint(
            ("request", null, Request),
            ("Gebäude.ttl", "Gebäude.ttl", "ttl"),
            ("sub/mont-aas.guideline", "mont-aas.guideline", "{}"));

        await endpoint.HandleAsync(_ct);

        Assert.Equal(StatusCodes.Status200OK, endpoint.HttpContext.Response.StatusCode);
        Assert.Empty(endpoint.Response.Services);
        await _registrations.Received(1).PrepareAsync("aasx", "op-1", "orch-prod-aasx",
            Arg.Is<IReadOnlyDictionary<string, Dictionary<string, string?>>>(s => s["aasx-server"].ContainsKey("app.client")));
        Assert.Equal(new Dictionary<string, string> { ["Gebäude.ttl"] = "ttl", ["sub/mont-aas.guideline"] = "{}" }, _checked);
        Assert.Equal(
            [("sub/mont-aas.guideline", AppModelKind.Guideline, _store.HashOf("{}"), 2L), ("Gebäude.ttl", AppModelKind.Ontology, _store.HashOf("ttl"), 3L)],
            _repository.Files.OrderByDescending(f => f.Path, StringComparer.Ordinal).Select(f => (f.Path, f.Kind, f.Hash, f.Size)));
        Assert.Equal(2, _store.Hashes().Count);
    }

    [Fact]
    public async Task AFileThatIsNoModel_FailsThePrepare_AndNothingStays()
    {
        var endpoint = Endpoint(("request", null, Request), ("mont-aas.ttl", "mont-aas.ttl", "ttl"), ("readme.md", "readme.md", "# x"));

        await endpoint.HandleAsync(_ct);

        Assert.Equal(StatusCodes.Status400BadRequest, endpoint.HttpContext.Response.StatusCode);
        Assert.Contains(endpoint.ValidationFailures, f => f.ErrorMessage.StartsWith("readme.md:"));
        await _registrations.DidNotReceiveWithAnyArgs().PrepareAsync(default!, default!, default!, default!);
        Assert.Empty(_repository.Files);
        Assert.Empty(_store.Hashes());
    }

    [Fact]
    public async Task WithoutTheFieldRequest_ThePrepareFails()
    {
        var endpoint = Endpoint(("mont-aas.ttl", "mont-aas.ttl", "ttl"));

        await endpoint.HandleAsync(_ct);

        Assert.Equal(StatusCodes.Status400BadRequest, endpoint.HttpContext.Response.StatusCode);
        Assert.Empty(_store.Hashes());
    }
}
