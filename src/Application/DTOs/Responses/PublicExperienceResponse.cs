
using Domain.Entities;

namespace Application.DTOs.Responses;

/// <summary>
/// US07 AC09: Experience details available to tourists before selection.
/// US14 AC06: Returns the ranking position, average rating score
/// and total number of ratings in the public catalog.
/// </summary>
public record PublicExperienceResponse(
    Guid Id,
    Guid SegmentId,
    string Title,
    string Description,
    double Latitude,
    double Longitude,
    string PricingType,
    decimal Price,
    int? DurationMinutes,
    int? CancellationDeadlineHours,
    IReadOnlyList<ExperienceTimeSlotResponse> TimeSlots,
    int? Position = null,
    decimal? AverageScore = null,
    int RatingCount = 0)
{
    /// <summary>
    /// Maps an experience proposal to its public response.
    /// US14 AC06: includes its position (null when ranking is disabled),
    /// average score and rating count.
    /// </summary>
    public static PublicExperienceResponse FromEntity(
        ExperienceProposal proposal,
        int? position = null,
        decimal? averageScore = null,
        int ratingCount = 0) => new(
            proposal.Id,
            proposal.SegmentId,
            proposal.Title,
            proposal.Description,
            proposal.Latitude,
            proposal.Longitude,
            proposal.PricingType.ToString(),
            proposal.Price,
            proposal.DurationMinutes,
            proposal.CancellationDeadlineHours,
            ExperienceTimeSlotResponse.FromProposal(proposal),
            position,
            averageScore,
            ratingCount);
}
