namespace Application.DTOs.Responses;

public record ItineraryParticipationResponse(
    Guid ItineraryId,
    string ItineraryStatus,
    string ParticipationStatus,
    bool CanAcceptProposals,
    IReadOnlyList<ItinerarySegmentDetailResponse> Segments,
    IReadOnlyList<ParticipationHistoryEntryResponse> History
);

