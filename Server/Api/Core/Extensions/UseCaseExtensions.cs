// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Gaeco.UseCase.Projection;
using Gaeco.PlatformConfig.Api.Core.Options;
using Gaeco.PlatformConfig.Api.Services.Apps;
using Gaeco.PlatformConfig.Api.Services.Kafka;
using Gaeco.PlatformConfig.Infrastructure;

namespace Gaeco.PlatformConfig.Api.Core.Extensions;

/// <summary>The use cases the admin assigns to the apps.</summary>
public static class UseCaseExtensions
{
    /// <summary>
    /// Reads the use cases into the server's database (Gaeco.UseCase.Projection, consumer group
    /// <c>&lt;Keycloak:ClientId&gt;.usecase</c>, with the server's own login) and drops deleted ones from the
    /// assignments. Without <see cref="KafkaOptions.Address"/> there are no use cases.
    /// </summary>
    public static IServiceCollection AddUseCases(this IServiceCollection services, IConfiguration configuration)
    {
        var kafka = configuration.GetSection(KafkaOptions.SectionName).Get<KafkaOptions>() ?? new KafkaOptions();
        if (string.IsNullOrWhiteSpace(kafka.Address))
        {
            services.AddScoped<IUseCaseCatalog, NoUseCases>();
            return services;
        }

        var keycloak = configuration.GetSection(KeycloakOptions.SectionName).Get<KeycloakOptions>()
            ?? throw new InvalidOperationException($"The section {KeycloakOptions.SectionName} is missing.");
        services.AddUseCaseProjection<PlatformConfigDbContext>(o =>
        {
            o.ConsumerGroup = $"{keycloak.ClientId}.usecase";
            o.BootstrapServers = kafka.Address;
            o.ConfigureKafka = config => KafkaAclManager.ApplyLogin(config, kafka, keycloak);
        });
        services.AddUseCaseProjectionHandler<UseCaseAssignmentCleanup>();
        return services;
    }
}
