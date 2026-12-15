namespace Application.DTOs.Responses;

public record ItinerarySegmentDetailResponse(
    Guid Id,
    Guid ItineraryId,
    int Position,
    Guid FromStopId,
    string FromStopName,
    Guid ToStopId,
    string ToStopName
);

