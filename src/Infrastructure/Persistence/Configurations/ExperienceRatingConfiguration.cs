
using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

/// <summary>
/// Entity Framework configuration for anonymous experience ratings.
/// US13 AC02, AC03, AC04, AC07.
/// </summary>
public class ExperienceRatingConfiguration : IEntityTypeConfiguration<ExperienceRating>
{
    public void Configure(EntityTypeBuilder<ExperienceRating> builder)
    {
        builder.ToTable("experience_ratings", table =>
        {
            // US13 AC02: Score must be between 1 and 5.
            table.HasCheckConstraint(
                "CK_experience_ratings_Score",
                "\"Score\" >= 1 AND \"Score\" <= 5");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.ExperienceProposalId)
            .IsRequired();

        builder.Property(x => x.SessionId)
            .IsRequired();

        builder.Property(x => x.Score)
            .IsRequired();

        builder.Property(x => x.Comment)
            .HasMaxLength(500)
            .IsRequired(false);

        builder.Property(x => x.CreatedAtUtc)
            .IsRequired();

        // US13 AC07: Comment moderation information.
        builder.Property(x => x.IsCommentHidden)
            .IsRequired()
            .HasDefaultValue(false);

        builder.Property(x => x.CommentModerationReason)
            .IsRequired(false);

        builder.Property(x => x.CommentHiddenAtUtc)
            .IsRequired(false);

        // US13 AC04: One rating per anonymous session and experience.
        builder.HasIndex(x => new
        {
            x.ExperienceProposalId,
            x.SessionId
        })
        .IsUnique();

        builder.HasOne<ExperienceProposal>()
            .WithMany()
            .HasForeignKey(x => x.ExperienceProposalId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
    }
}
