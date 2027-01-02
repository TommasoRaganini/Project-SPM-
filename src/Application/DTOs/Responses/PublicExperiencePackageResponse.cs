
using Domain.Entities;

namespace Application.DTOs.Responses;

/// <summary>
/// US09 AC04, AC05: Public representation of a selectable approved experience package.
/// </summary>
public record PublicExperiencePackageResponse(
    Guid Id,
    Guid SegmentId,
    string Name,
    decimal Price,
    decimal IncludedExperiencesSumPrice,
    int VersionNumber,
    IReadOnlyList<PublicExperienceResponse> IncludedExperiences)
{
    public static PublicExperiencePackageResponse FromEntity(
        ExperiencePackage package,
        IReadOnlyDictionary<Guid, ExperienceProposal> proposalsById)
    {
        var active = package.ActiveApprovedVersion!;
        var included = active.Items
            .Select(i => proposalsById.TryGetValue(i.ProposalId, out var proposal) ? proposal : null)
            .Where(p => p != null)
            .Select(p => PublicExperienceResponse.FromEntity(p!, 0, null, 0))
            .OrderBy(item => item.Id)
            .ToList();

        return new PublicExperiencePackageResponse(
            package.Id,
            package.SegmentId,
            active.Name,
            active.Price,
            included.Sum(i => i.Price),
            active.VersionNumber,
            included);
    }
}
