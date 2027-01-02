
namespace Application.DTOs.Responses;

/// <summary>
/// Represents a detailed itinerary segment.
/// US14 AC01: Exposes whether experience ranking is enabled.
/// </summary>
public record ItinerarySegmentDetailResponse(
    Guid Id,
    Guid ItineraryId,
    int Position,
    Guid FromStopId,
    string FromStopName,
    Guid ToStopId,
    string ToStopName,
    bool IsRankingEnabled = false);
