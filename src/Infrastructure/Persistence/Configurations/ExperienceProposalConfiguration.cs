
using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public class ExperienceProposalConfiguration : IEntityTypeConfiguration<ExperienceProposal>
{
    public void Configure(EntityTypeBuilder<ExperienceProposal> builder)
    {
        builder.ToTable("experience_proposals", table => table.HasCheckConstraint(
            "CK_experience_proposals_CancellationDeadlineHours",
            "\"CancellationDeadlineHours\" >= 0"));

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.ItineraryId)
            .IsRequired();

        builder.Property(x => x.SegmentId)
            .IsRequired();

        builder.Property(x => x.OperatorId)
            .IsRequired()
            .HasMaxLength(ExperienceProposal.MaxOperatorIdLength);

        builder.Property(x => x.Title)
            .IsRequired()
            .HasMaxLength(ExperienceProposal.MaxTitleLength);

        builder.Property(x => x.Description)
            .IsRequired()
            .HasMaxLength(ExperienceProposal.MaxDescriptionLength);

        builder.Property(x => x.Latitude)
            .IsRequired();

        builder.Property(x => x.Longitude)
            .IsRequired();

        builder.Property(x => x.PricingType)
            .IsConcurrencyToken()
            .HasConversion<string>()
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(x => x.Price)
            .IsConcurrencyToken()
            .HasPrecision(10, 2)
            .IsRequired();

        builder.Property(x => x.DurationMinutes);

        builder.Property(x => x.CancellationDeadlineHours)
            .IsConcurrencyToken();

        builder.Property(x => x.SourceProposalId);

        builder.Property(x => x.CopiedAtUtc);

        builder.Property(x => x.Status)
            .IsConcurrencyToken()
            .HasConversion<string>()
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(x => x.CreatedAtUtc)
            .IsRequired();

        // US14 AC03: stores the proposal approval date for ranking tie-breaks.
        builder.Property(x => x.ApprovedAtUtc)
            .IsRequired(false);

        builder.Ignore(x => x.State);

        builder.HasOne<Itinerary>()
            .WithMany()
            .HasForeignKey(x => x.ItineraryId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<ItinerarySegment>()
            .WithMany()
            .HasForeignKey(x => x.SegmentId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<ExperienceProposal>()
            .WithMany()
            .HasForeignKey(x => x.SourceProposalId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(x => new { x.ItineraryId, x.SegmentId });
        builder.HasIndex(x => x.OperatorId);
    }
}
