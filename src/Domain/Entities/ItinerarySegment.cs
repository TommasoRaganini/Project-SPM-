
using Domain.Common;

namespace Domain.Entities;

/// <summary>
/// Represents a route segment connecting two consecutive fixed stops of an itinerary.
/// US14 AC01: Experience ranking is disabled by default and can be enabled or disabled.
/// </summary>
public class ItinerarySegment
{
    public Guid Id { get; private set; }
    public Guid ItineraryId { get; private set; }
    public Guid FromStopId { get; private set; }
    public Guid ToStopId { get; private set; }
    public int Position { get; private set; }

    /// <summary>
    /// Indicates whether experience ranking is enabled for this segment.
    /// US14 AC01.
    /// </summary>
    public bool IsRankingEnabled { get; private set; } = false;

    // Private constructor for EF Core materialization
    private ItinerarySegment()
    {
    }

    public static Result<ItinerarySegment> Create(
        Guid itineraryId,
        Guid fromStopId,
        Guid toStopId,
        int position)
    {
        var errors = new List<string>();

        if (itineraryId == Guid.Empty)
            errors.Add("Itinerary identifier is required.");

        if (fromStopId == Guid.Empty)
            errors.Add("Origin stop identifier is required.");

        if (toStopId == Guid.Empty)
            errors.Add("Destination stop identifier is required.");

        if (fromStopId != Guid.Empty && fromStopId == toStopId)
            errors.Add("A segment must connect two distinct consecutive stops.");

        if (position < 1)
            errors.Add("Segment position must be greater than or equal to 1.");

        if (errors.Count > 0)
            return Result<ItinerarySegment>.Failure(errors);

        return Result<ItinerarySegment>.Success(new ItinerarySegment
        {
            Id = Guid.NewGuid(),
            ItineraryId = itineraryId,
            FromStopId = fromStopId,
            ToStopId = toStopId,
            Position = position,
            IsRankingEnabled = false
        });
    }

    /// <summary>
    /// Enables or disables experience ranking for this segment.
    /// US14 AC01.
    /// </summary>
    public void SetRankingEnabled(bool enabled)
    {
        IsRankingEnabled = enabled;
    }

    internal void SetPosition(int position) => Position = position;
}
