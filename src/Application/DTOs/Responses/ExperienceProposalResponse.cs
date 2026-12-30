using Domain.Entities;

namespace Application.DTOs.Responses;

public record ExperienceProposalResponse(
    Guid Id,
    Guid ItineraryId,
    Guid SegmentId,
    string OperatorId,
    string Title,
    string Description,
    double Latitude,
    double Longitude,
    string PricingType,
    decimal Price,
    int? DurationMinutes,
    int? CancellationDeadlineHours,
    string Status,
    bool IsSelectableByTourist,
    Guid? SourceProposalId,
    DateTime? CopiedAtUtc,
    DateTime CreatedAtUtc,
    IReadOnlyList<ExperienceTimeSlotResponse> TimeSlots
)
{
    public static ExperienceProposalResponse FromEntity(ExperienceProposal proposal) => new(
        proposal.Id,
        proposal.ItineraryId,
        proposal.SegmentId,
        proposal.OperatorId,
        proposal.Title,
        proposal.Description,
        proposal.Latitude,
        proposal.Longitude,
        proposal.PricingType.ToString(),
        proposal.Price,
        proposal.DurationMinutes,
        proposal.CancellationDeadlineHours,
        proposal.Status.ToString(),
        proposal.State.IsSelectableByTourist,
        proposal.SourceProposalId,
        proposal.CopiedAtUtc,
        proposal.CreatedAtUtc,
        ExperienceTimeSlotResponse.FromProposal(proposal)
    );
}

