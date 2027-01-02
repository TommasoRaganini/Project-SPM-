
using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public class ItinerarySegmentConfiguration : IEntityTypeConfiguration<ItinerarySegment>
{
    public void Configure(EntityTypeBuilder<ItinerarySegment> builder)
    {
        builder.ToTable("itinerary_segments");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.ItineraryId)
            .IsRequired();

        builder.Property(x => x.FromStopId)
            .IsRequired();

        builder.Property(x => x.ToStopId)
            .IsRequired();

        builder.Property(x => x.Position)
            .IsRequired();

        // US14 AC01: Ranking disabled by default.
        builder.Property(x => x.IsRankingEnabled)
            .IsRequired()
            .HasDefaultValue(false);

        builder.HasIndex(x => new { x.ItineraryId, x.Position });

        builder.HasOne<ItineraryStop>()
            .WithMany()
            .HasForeignKey(x => x.FromStopId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<ItineraryStop>()
            .WithMany()
            .HasForeignKey(x => x.ToStopId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
