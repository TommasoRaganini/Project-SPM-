using Domain.Common;

namespace Domain.Entities;

/// <summary>
/// Join entity linking a package version to an included experience proposal.
/// </summary>
public class ExperiencePackageVersionItem
{
    public Guid PackageVersionId { get; private set; }
    public Guid ProposalId { get; private set; }

    // Private constructor for EF Core materialization
    private ExperiencePackageVersionItem()
    {
    }

    public static Result<ExperiencePackageVersionItem> Create(Guid packageVersionId, Guid proposalId)
    {
        if (packageVersionId == Guid.Empty)
            return Result<ExperiencePackageVersionItem>.Failure("Package version identifier is required.");

        if (proposalId == Guid.Empty)
            return Result<ExperiencePackageVersionItem>.Failure("Experience proposal identifier is required.");

        return Result<ExperiencePackageVersionItem>.Success(new ExperiencePackageVersionItem
        {
            PackageVersionId = packageVersionId,
            ProposalId = proposalId
        });
    }
}

