
namespace Application.DTOs.Responses;

/// <summary>
/// Represents an itinerary segment.
/// US14 AC01: Exposes whether experience ranking is enabled.
/// </summary>
public record ItinerarySegmentResponse(
    Guid FromStopId,
    Guid ToStopId,
    bool IsRankingEnabled = false);
