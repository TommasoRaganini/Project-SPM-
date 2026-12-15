using Domain.Entities;

namespace Application.DTOs.Responses;

public record ParticipationHistoryEntryResponse(
    Guid Id,
    Guid ItineraryId,
    string PreviousStatus,
    string NewStatus,
    string EditorId,
    DateTime ChangedAtUtc
)
{
    public static ParticipationHistoryEntryResponse FromEntity(
        ItineraryParticipationHistoryEntry entry) => new(
        entry.Id,
        entry.ItineraryId,
        entry.PreviousStatus.ToString(),
        entry.NewStatus.ToString(),
        entry.EditorId,
        entry.ChangedAtUtc
    );
}

