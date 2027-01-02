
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
        IReadOnlyDictionary<Guid, ExperienceProposal> proposalsById,
        IReadOnlyDictionary<Guid, PublicExperienceResponse>? publicExperiencesById = null)
    {
        var active = package.ActiveApprovedVersion!;
        var included = active.Items
            .Select(i =>
            {
                if (publicExperiencesById != null &&
                    publicExperiencesById.TryGetValue(i.ProposalId, out var publicExp))
                {
                    return publicExp;
                }

                return proposalsById.TryGetValue(i.ProposalId, out var proposal)
                    ? PublicExperienceResponse.FromEntity(proposal)
                    : null;
            })
            .Where(p => p != null)
            .Select(p => p!)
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
