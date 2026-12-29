using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public class ExperiencePackageVersionConfiguration : IEntityTypeConfiguration<ExperiencePackageVersion>
{
    public void Configure(EntityTypeBuilder<ExperiencePackageVersion> builder)
    {
        builder.ToTable("experience_package_versions");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        // US09 AC03: Detect edits made after the version was loaded for review.
        builder.Property<uint>("xmin").IsRowVersion();

        builder.Property(x => x.PackageId)
            .IsRequired();

        builder.Property(x => x.VersionNumber)
            .IsRequired();

        builder.Property(x => x.Name)
            .IsRequired()
            .HasMaxLength(ExperiencePackageVersion.MaxNameLength);

        builder.Property(x => x.Price)
            .IsConcurrencyToken()
            .HasPrecision(10, 2)
            .IsRequired();

        builder.Property(x => x.Status)
            .IsConcurrencyToken()
            .HasConversion<string>()
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(x => x.AuthorOperatorId)
            .IsRequired()
            .HasMaxLength(ExperiencePackageVersion.MaxOperatorIdLength);

        builder.Property(x => x.CreatedAtUtc)
            .IsRequired();

        builder.Property(x => x.ReviewedByEditorId)
            .HasMaxLength(ExperiencePackageVersion.MaxEditorIdLength);

        builder.Property(x => x.ReviewedAtUtc);

        builder.Property(x => x.OutcomeReason)
            .HasMaxLength(ExperiencePackageVersion.MaxOutcomeReasonLength);

        builder.Ignore(x => x.State);

        builder.HasMany(x => x.Items)
            .WithOne()
            .HasForeignKey(i => i.PackageVersionId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(x => x.Items)
            .HasField("_items")
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(x => new { x.PackageId, x.VersionNumber })
            .IsUnique();

        // US10 AC06: At most one pending modification per package.
        builder.HasIndex(x => x.PackageId, "IX_experience_package_versions_PackageId_Pending")
            .IsUnique()
            .HasFilter("\"Status\" = 'PendingApproval'");

        // At most one active Approved version per package.
        builder.HasIndex(x => x.PackageId, "IX_experience_package_versions_PackageId_Approved")
            .IsUnique()
            .HasFilter("\"Status\" = 'Approved'");
    }
}

