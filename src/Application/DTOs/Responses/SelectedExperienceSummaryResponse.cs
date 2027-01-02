
using Domain.Common;
using Domain.Entities;

namespace Application.DTOs.Responses;

/// <summary>
/// US12 AC04: Only the personalization summary includes the tourist's visit details.
/// </summary>
public record SelectedExperienceSummaryResponse(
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
    DateTimeOffset? PlannedDateTime,
    DateTimeOffset? CancellationExpiry,
    string? CancellationStatus)
    : PublicExperienceResponse(
        Id,
        SegmentId,
        Title,
        Description,
        Latitude,
        Longitude,
        PricingType,
        Price,
        DurationMinutes,
        CancellationDeadlineHours,
        TimeSlots,
        0,
        null,
        0)
{
    public static SelectedExperienceSummaryResponse FromVisit(
        ExperienceProposal proposal,
        PlannedVisit visit) =>
        new(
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
            visit.PlannedDateTime,
            visit.CancellationExpiry,
            StatusMessage(visit.Status));

    internal const string ExpiredMessage = "Cancellation deadline expired";

    private static string? StatusMessage(CancellationStatus? status) => status switch
    {
        Domain.Common.CancellationStatus.StillPossible => "Cancellation still possible",
        Domain.Common.CancellationStatus.DeadlineExpired => ExpiredMessage,
        _ => null
    };
}
