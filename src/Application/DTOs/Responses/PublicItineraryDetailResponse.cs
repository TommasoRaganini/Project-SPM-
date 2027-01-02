
using Domain.Entities;

namespace Application.DTOs.Responses;

/// <summary>
/// Detailed response model for viewing a published itinerary and its ordered stops.
/// US14 AC06: Includes public experience data with ranking position,
/// average rating score and rating count.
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
        IReadOnlyList<PublicExperienceResponse> experiences,
        IReadOnlyCollection<ExperienceProposal> proposals,
        IReadOnlyCollection<ExperiencePackage> packages)
    {
        var proposalsById = proposals.ToDictionary(p => p.Id);
        var publicExperiencesById = experiences.ToDictionary(e => e.Id);

        return new(
            itinerary.Id,
            itinerary.Title,
            itinerary.Theme,
            itinerary.Description,
            itinerary.GeographicalArea,
            itinerary.GetOrderedStops()
                .Select(ItineraryStopResponse.FromEntity)
                .ToList(),
            experiences,
            packages
                .Where(package => package.EvaluateAvailability(proposals).IsSelectable)
                .OrderBy(package => package.CreatedAtUtc)
                .ThenBy(package => package.Id)
                .Select(package =>
                    PublicExperiencePackageResponse.FromEntity(package, proposalsById, publicExperiencesById))
                .ToList()
        );
    }
}
