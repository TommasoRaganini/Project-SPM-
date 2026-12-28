using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public class ItineraryConfiguration : IEntityTypeConfiguration<Itinerary>
{
    public void Configure(EntityTypeBuilder<Itinerary> builder)
    {
        builder.ToTable("itineraries");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Title)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(x => x.Theme)
            .IsRequired()
            .HasMaxLength(100);

        builder.Property(x => x.Description)
            .IsRequired()
            .HasMaxLength(2000);

        builder.Property(x => x.GeographicalArea)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(x => x.ResponsibleEditorId)
            .IsRequired()
            .HasMaxLength(100);

        builder.Property(x => x.CreatedAtUtc)
            .IsRequired();

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(x => x.ParticipationStatus)
            .IsConcurrencyToken()
            .HasConversion<string>()
            .HasMaxLength(50)
            .IsRequired()
            .HasDefaultValue(Domain.States.ParticipationStatus.Closed);

        // State Pattern is managed in-memory
        builder.Ignore(x => x.State);
        builder.Ignore(x => x.ParticipationState);

        // One-to-Many: fixed stops
        builder.HasMany(x => x.Stops)
            .WithOne()
            .HasForeignKey(s => s.ItineraryId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(x => x.Stops)
            .HasField("_stops")
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        // One-to-Many: consecutive segments
        builder.HasMany(x => x.Segments)
            .WithOne()
            .HasForeignKey(s => s.ItineraryId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(x => x.Segments)
            .HasField("_segments")
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        // One-to-Many: participation status change history (US06 AC06)
        builder.HasMany(x => x.ParticipationHistory)
            .WithOne()
            .HasForeignKey(h => h.ItineraryId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(x => x.ParticipationHistory)
            .HasField("_participationHistory")
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        // One-to-Many: operator experience proposals
        builder.HasMany(x => x.Proposals)
            .WithOne()
            .HasForeignKey(p => p.ItineraryId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(x => x.Proposals)
            .HasField("_proposals")
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        // One-to-Many: operator experience packages (US09, US10)
        builder.HasMany(x => x.Packages)
            .WithOne()
            .HasForeignKey(p => p.ItineraryId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(x => x.Packages)
            .HasField("_packages")
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
