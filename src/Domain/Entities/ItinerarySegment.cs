using Domain.Common;

namespace Domain.Entities;

/// <summary>
/// Represents a route segment connecting two consecutive fixed stops of an itinerary.
/// </summary>
public class ItinerarySegment
{
    public Guid Id { get; private set; }
    public Guid ItineraryId { get; private set; }
    public Guid FromStopId { get; private set; }
    public Guid ToStopId { get; private set; }
    public int Position { get; private set; }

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
            Position = position
        });
    }

    internal void SetPosition(int position) => Position = position;
}

