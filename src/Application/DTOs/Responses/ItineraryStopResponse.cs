using Domain.Entities;

namespace Application.DTOs.Responses;

public class ItineraryStopResponse
{
    public Guid Id { get; set; }

    public Guid ItineraryId { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public double Latitude { get; set; }

    public double Longitude { get; set; }

    public int Position { get; set; }

    public static ItineraryStopResponse FromEntity(ItineraryStop stop) => new()
    {
        Id = stop.Id,
        ItineraryId = stop.ItineraryId,
        Name = stop.Name,
        Description = stop.Description,
        Latitude = stop.Latitude,
        Longitude = stop.Longitude,
        Position = stop.Position
    };
}