using Domain.Entities;

namespace Application.DTOs.Responses;

/// <summary>
/// Detailed response model for viewing a published itinerary and its ordered stops.
/// </summary>
public record PublicItineraryDetailResponse(
    Guid Id,
    string Title,
    string Theme,
    string Description,
    string GeographicalArea,
    IReadOnlyList<ItineraryStopResponse> Stops,
    IReadOnlyList<PublicExperienceResponse> Experiences,
    IReadOnlyList<PublicExperiencePackageResponse> Packages
)
{
    public static PublicItineraryDetailResponse FromEntity(
        Itinerary itinerary,
        IReadOnlyCollection<ExperienceProposal> proposals,
        IReadOnlyCollection<ExperiencePackage> packages)
    {
        var proposalsById = proposals.ToDictionary(p => p.Id);

        return new(
            itinerary.Id,
            itinerary.Title,
            itinerary.Theme,
            itinerary.Description,
            itinerary.GeographicalArea,
            itinerary.GetOrderedStops().Select(ItineraryStopResponse.FromEntity).ToList(),
            proposals
                .Where(proposal => proposal.State.IsSelectableByTourist)
                .Select(PublicExperienceResponse.FromEntity)
                .ToList(),
            packages
                .Where(package => package.EvaluateAvailability(proposals).IsSelectable)
                .OrderBy(package => package.CreatedAtUtc)
                .ThenBy(package => package.Id)
                .Select(package => PublicExperiencePackageResponse.FromEntity(package, proposalsById))
                .ToList()
        );
    }
}

