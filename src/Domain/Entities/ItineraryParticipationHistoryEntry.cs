using Domain.Common;
using Domain.States;

namespace Domain.Entities;

/// <summary>
/// Immutable audit entry recording a change in an itinerary's operator participation status.
/// </summary>
public class ItineraryParticipationHistoryEntry
{
    public Guid Id { get; private set; }
    public Guid ItineraryId { get; private set; }
    public ParticipationStatus PreviousStatus { get; private set; }
    public ParticipationStatus NewStatus { get; private set; }
    public string EditorId { get; private set; } = string.Empty;
    public DateTime ChangedAtUtc { get; private set; }

    // Private constructor for EF Core materialization
    private ItineraryParticipationHistoryEntry()
    {
    }

    public static Result<ItineraryParticipationHistoryEntry> Create(
        Guid itineraryId,
        ParticipationStatus previousStatus,
        ParticipationStatus newStatus,
        string? editorId,
        DateTime changedAtUtc)
    {
        var errors = new List<string>();

        if (itineraryId == Guid.Empty)
            errors.Add("Itinerary identifier is required.");

        if (string.IsNullOrWhiteSpace(editorId))
            errors.Add("Authorized editor identifier is required.");

        if (previousStatus == newStatus)
            errors.Add("Participation status change requires distinct previous and new states.");

        if (errors.Count > 0)
            return Result<ItineraryParticipationHistoryEntry>.Failure(errors);

        return Result<ItineraryParticipationHistoryEntry>.Success(new ItineraryParticipationHistoryEntry
        {
            Id = Guid.NewGuid(),
            ItineraryId = itineraryId,
            PreviousStatus = previousStatus,
            NewStatus = newStatus,
            EditorId = editorId!.Trim(),
            ChangedAtUtc = changedAtUtc
        });
    }
}

