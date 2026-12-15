// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Text.Json;
using Gaeco.UseCase.Projection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Gaeco.PlatformConfig.Domain.Models;

namespace Gaeco.PlatformConfig.Infrastructure;

/// <summary>
/// Entity Framework Core database context of the PlatformConfig Server: the registrations of the apps, their models
/// and use cases, and the projection of the use cases (tables <c>usecase_*</c>, written by Gaeco.UseCase.Projection).
/// </summary>
public class PlatformConfigDbContext : DbContext
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Gets or sets the DbSet for the registrations of the installed packages.
    /// </summary>
    public DbSet<AppRegistration> AppRegistrations { get; set; }

    /// <summary>
    /// Gets or sets the DbSet for the deployments of the packages.
    /// </summary>
    public DbSet<AppDeployment> AppDeployments { get; set; }

    /// <summary>
    /// Gets or sets the DbSet for what the snapshots of the AppOrchestrator reported per client.
    /// </summary>
    public DbSet<AppObservation> AppObservations { get; set; }

    /// <summary>
    /// Gets or sets the DbSet for the package each claimed client belongs to.
    /// </summary>
    public DbSet<AppClientOwner> AppClientOwners { get; set; }

    /// <summary>
    /// Gets or sets the DbSet for the models the packages bring.
    /// </summary>
    public DbSet<AppModel> AppModels { get; set; }

    /// <summary>
    /// Gets or sets the DbSet for the model files of the prepared deployments.
    /// </summary>
    public DbSet<AppModelFile> AppModelFiles { get; set; }

    /// <summary>
    /// Gets or sets the DbSet for the last snapshot of the AppOrchestrator.
    /// </summary>
    public DbSet<PluginSnapshot> PluginSnapshots { get; set; }

    /// <summary>
    /// Gets or sets the DbSet for the use cases the admin assigned to the app clients.
    /// </summary>
    public DbSet<AppUseCaseAssignment> AppUseCaseAssignments { get; set; }

    /// <summary>
    /// Initializes a new instance of the <see cref="PlatformConfigDbContext"/> class.
    /// </summary>
    /// <param name="options">The options to be used by the DbContext.</param>
    public PlatformConfigDbContext(DbContextOptions<PlatformConfigDbContext> options) : base(options)
    {
    }

    /// <summary>
    /// Configures the entity relationships and database schema.
    /// </summary>
    /// <param name="modelBuilder">The builder being used to construct the model for the context.</param>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<AppRegistration>(r =>
        {
            r.HasKey(e => e.PackageId);
            r.Property(e => e.PackageId).HasMaxLength(200);
            Json(r.Property(e => e.Clients));
        });

        modelBuilder.Entity<AppDeployment>(d =>
        {
            d.HasKey(e => e.OperationId);
            d.Property(e => e.OperationId).HasMaxLength(200);
            d.Property(e => e.PackageId).HasMaxLength(200);
            d.Property(e => e.State).HasConversion<string>().HasMaxLength(20);
            d.HasIndex(e => e.State);
            Json(d.Property(e => e.Clients));
            Json(d.Property(e => e.Added));
        });

        modelBuilder.Entity<AppObservation>(o =>
        {
            o.HasKey(e => e.ClientId);
            o.Property(e => e.ClientId).HasMaxLength(200);
            o.Property(e => e.Project).HasMaxLength(200);
            Json(o.Property(e => e.Client));
        });

        modelBuilder.Entity<AppClientOwner>(o =>
        {
            o.HasKey(e => e.ClientId);
            o.Property(e => e.ClientId).HasMaxLength(200);
            o.Property(e => e.PackageId).HasMaxLength(200);
            o.HasIndex(e => e.PackageId);
        });

        modelBuilder.Entity<AppModel>(m =>
        {
            m.HasKey(e => new { e.PackageId, e.Path });
            m.Property(e => e.PackageId).HasMaxLength(200);
            m.Property(e => e.Path).HasMaxLength(500);
            m.Property(e => e.Kind).HasConversion<string>().HasMaxLength(20);
            m.Property(e => e.Hash).HasMaxLength(64);
            m.Property(e => e.UploadedHash).HasMaxLength(64);
        });

        modelBuilder.Entity<AppModelFile>(f =>
        {
            f.HasKey(e => new { e.OperationId, e.Path });
            f.Property(e => e.OperationId).HasMaxLength(200);
            f.Property(e => e.PackageId).HasMaxLength(200);
            f.HasIndex(e => e.PackageId);
            f.Property(e => e.Path).HasMaxLength(500);
            f.Property(e => e.Kind).HasConversion<string>().HasMaxLength(20);
            f.Property(e => e.Hash).HasMaxLength(64);
        });

        modelBuilder.Entity<PluginSnapshot>(s =>
        {
            s.HasKey(e => e.Id);
            s.Property(e => e.Id).ValueGeneratedNever();
            s.Property(e => e.Plugins).HasColumnType("jsonb");
            s.Property(e => e.Containers).HasColumnType("jsonb");
        });

        modelBuilder.Entity<AppUseCaseAssignment>(a =>
        {
            a.HasKey(e => e.ClientId);
            a.Property(e => e.ClientId).HasMaxLength(200);
        });

        modelBuilder.ApplyUseCaseProjection(tablePrefix: "usecase_");
    }

    /// <summary>
    /// Stores a value that is only ever read and written whole as one JSON column. Changes inside it
    /// are found by comparing its JSON.
    /// </summary>
    private static void Json<T>(PropertyBuilder<T> property) where T : class =>
        property
            .HasColumnType("jsonb")
            .HasConversion(
                value => JsonSerializer.Serialize(value, JsonOptions),
                json => JsonSerializer.Deserialize<T>(json, JsonOptions)!,
                new ValueComparer<T>(
                    (a, b) => JsonSerializer.Serialize(a, JsonOptions) == JsonSerializer.Serialize(b, JsonOptions),
                    value => JsonSerializer.Serialize(value, JsonOptions).GetHashCode(),
                    value => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value, JsonOptions), JsonOptions)!));
}
