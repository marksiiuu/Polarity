using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Text;
using Polarity.domain.entities;
using static Microsoft.EntityFrameworkCore.DbLoggerCategory.Database;

namespace Polarity.infrastructure.data
{
    public class MasterErpDbContext : IdentityDbContext<ApplicationUser>
    {
        public DbSet<Company> Companies => Set<Company>();

        public DbSet<CompanyDatabase> CompanyDatabases => Set<CompanyDatabase>();

        public DbSet<TenantModule> TenantModules => Set<TenantModule>();

        public DbSet<TenantSubscription> TenantSubscriptions => Set<TenantSubscription>();

        public DbSet<PlatformSetting> PlatformSettings => Set<PlatformSetting>();

        public MasterErpDbContext(DbContextOptions<MasterErpDbContext> options) : base(options) { }

        public DbSet<Device> Devices { get; set; }

        protected override void OnModelCreating(ModelBuilder builder)

        {

            base.OnModelCreating(builder);
            
            builder.Entity<ApplicationUser>()
                .HasOne(x => x.Company)
                .WithMany()
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);



            builder.Entity<Company>(entity =>

            {

                entity.HasKey(x => x.CompanyId);



                entity.Property(x => x.CompanyCode)

                  .HasMaxLength(50)

                  .IsRequired();



                entity.Property(x => x.CompanyName)

                  .HasMaxLength(200)

                  .IsRequired();



                entity.HasIndex(x => x.CompanyCode)

                  .IsUnique();

            });



            builder.Entity<CompanyDatabase>(entity =>

            {

                entity.HasKey(x => x.CompanyDatabaseId);



                entity.Property(x => x.ServerName)

                  .HasMaxLength(200)

                  .IsRequired();



                entity.Property(x => x.DatabaseName)

                  .HasMaxLength(200)

                  .IsRequired();



                entity.HasOne(x => x.Company)

                  .WithMany()

                  .HasForeignKey(x => x.CompanyId)

                  .OnDelete(DeleteBehavior.Restrict);

            });

            builder.Entity<Device>(entity =>

            {

                entity.HasKey(x => x.DeviceId);



                entity.Property(x => x.DeviceCode)

                  .HasMaxLength(50)

                  .IsRequired();



                entity.Property(x => x.DeviceName)

                  .HasMaxLength(200)

                  .IsRequired();



                entity.HasOne(x => x.Company)

                  .WithMany(x => x.Devices)

                  .HasForeignKey(x => x.CompanyId)

                  .OnDelete(DeleteBehavior.Restrict);



                entity.HasIndex(x => new { x.CompanyId, x.DeviceCode })

                  .IsUnique();

            });

            builder.Entity<TenantModule>(entity =>
            {
                entity.HasKey(x => x.TenantModuleId);
                entity.Property(x => x.ModuleKey).HasMaxLength(40).IsRequired();
                entity.HasIndex(x => new { x.CompanyId, x.ModuleKey }).IsUnique();
            });

            builder.Entity<Company>(entity =>
            {
                entity.Property(x => x.EnterpriseTier).HasMaxLength(50).HasDefaultValue("Standard");
            });

            builder.Entity<TenantSubscription>(entity =>
            {
                entity.HasKey(x => x.TenantSubscriptionId);
                entity.HasIndex(x => x.CompanyId).IsUnique();
                entity.Property(x => x.PlanName).HasMaxLength(50).IsRequired();
                entity.Property(x => x.BillingCycle).HasMaxLength(20).IsRequired();
                entity.Property(x => x.MonthlyPrice).HasPrecision(18, 2);
                entity.Property(x => x.Status).HasMaxLength(25).IsRequired();
                entity.Property(x => x.Notes).HasMaxLength(400);
            });

            builder.Entity<PlatformSetting>(entity =>
            {
                entity.HasKey(x => x.PlatformSettingId);
                entity.Property(x => x.SettingKey).HasMaxLength(60).IsRequired();
                entity.HasIndex(x => x.SettingKey).IsUnique();
                entity.Property(x => x.Title).HasMaxLength(200).IsRequired();
                entity.Property(x => x.UpdatedBy).HasMaxLength(200);
            });

        }

    }
}
