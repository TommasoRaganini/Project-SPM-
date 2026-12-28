using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public class ExperiencePackageVersionItemConfiguration : IEntityTypeConfiguration<ExperiencePackageVersionItem>
{
    public void Configure(EntityTypeBuilder<ExperiencePackageVersionItem> builder)
    {
        builder.ToTable("experience_package_version_items");

        builder.HasKey(x => new { x.PackageVersionId, x.ProposalId });

        builder.HasOne<ExperienceProposal>()
            .WithMany()
            .HasForeignKey(x => x.ProposalId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

