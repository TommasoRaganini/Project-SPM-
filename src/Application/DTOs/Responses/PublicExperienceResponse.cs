using Domain.Entities;

namespace Application.DTOs.Responses;

/// <summary>
/// US07 AC09: Experience details available to tourists before selection.
/// </summary>
public record PublicExperienceResponse(
    Guid Id, Guid SegmentId, string Title, string Description,
    double Latitude, double Longitude, string PricingType, decimal Price,
    int? DurationMinutes, int? CancellationDeadlineHours,
    IReadOnlyList<ExperienceTimeSlotResponse> TimeSlots)
{
    public static PublicExperienceResponse FromEntity(ExperienceProposal proposal) => new(
        proposal.Id, proposal.SegmentId, proposal.Title, proposal.Description,
        proposal.Latitude, proposal.Longitude, proposal.PricingType.ToString(), proposal.Price,
        proposal.DurationMinutes, proposal.CancellationDeadlineHours,
        ExperienceTimeSlotResponse.FromProposal(proposal));
}
