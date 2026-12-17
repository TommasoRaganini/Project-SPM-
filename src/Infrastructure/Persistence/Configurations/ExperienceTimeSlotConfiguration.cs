using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public class ExperienceTimeSlotConfiguration : IEntityTypeConfiguration<ExperienceTimeSlot>
{
    public void Configure(EntityTypeBuilder<ExperienceTimeSlot> builder)
    {
        builder.ToTable("experience_time_slots");
        builder.HasKey(slot => slot.Id);
        builder.Property(slot => slot.Id).ValueGeneratedNever();
        builder.Property(slot => slot.Day).HasConversion<string>().HasMaxLength(9);
        builder.HasOne<ExperienceProposal>()
            .WithMany(proposal => proposal.TimeSlots)
            .HasForeignKey(slot => slot.ProposalId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
