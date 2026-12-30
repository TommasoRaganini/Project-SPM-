using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public class ExperiencePackageConfiguration : IEntityTypeConfiguration<ExperiencePackage>
{
    public void Configure(EntityTypeBuilder<ExperiencePackage> builder)
    {
        builder.ToTable("experience_packages");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.ItineraryId)
            .IsRequired();

        builder.Property(x => x.SegmentId)
            .IsRequired();

        builder.Property(x => x.OperatorId)
            .IsRequired()
            .HasMaxLength(ExperiencePackage.MaxOperatorIdLength);

        builder.Property(x => x.CreatedAtUtc)
            .IsRequired();

        builder.Property(x => x.IsWithdrawn)
            .IsConcurrencyToken()
            .IsRequired()
            .HasDefaultValue(false);

        builder.Property(x => x.WithdrawnAtUtc);

        builder.Property(x => x.RequiresUpdate)
            .IsConcurrencyToken()
            .IsRequired()
            .HasDefaultValue(false);

        builder.Property(x => x.RequiresUpdateReason)
            .HasMaxLength(500);

        builder.Property(x => x.RequiresUpdateSinceUtc);

        builder.Ignore(x => x.ActiveApprovedVersion);
        builder.Ignore(x => x.PendingVersion);
        builder.Ignore(x => x.CurrentVersion);
        builder.Ignore(x => x.LatestVersion);
        builder.Ignore(x => x.HasPendingModification);

        builder.HasOne<Itinerary>()
            .WithMany()
            .HasForeignKey(x => x.ItineraryId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<ItinerarySegment>()
            .WithMany()
            .HasForeignKey(x => x.SegmentId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(x => x.Versions)
            .WithOne()
            .HasForeignKey(v => v.PackageId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(x => x.Versions)
            .HasField("_versions")
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(x => new { x.ItineraryId, x.SegmentId });
        builder.HasIndex(x => x.OperatorId);
    }
}

