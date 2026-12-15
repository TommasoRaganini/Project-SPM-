using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public class ItineraryParticipationHistoryConfiguration : IEntityTypeConfiguration<ItineraryParticipationHistoryEntry>
{
    public void Configure(EntityTypeBuilder<ItineraryParticipationHistoryEntry> builder)
    {
        builder.ToTable("itinerary_participation_history");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.ItineraryId)
            .IsRequired();

        builder.Property(x => x.PreviousStatus)
            .HasConversion<string>()
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(x => x.NewStatus)
            .HasConversion<string>()
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(x => x.EditorId)
            .IsRequired()
            .HasMaxLength(100);

        builder.Property(x => x.ChangedAtUtc)
            .IsRequired();

        builder.HasIndex(x => new { x.ItineraryId, x.ChangedAtUtc });
    }
}

