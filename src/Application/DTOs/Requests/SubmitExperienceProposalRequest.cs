namespace Application.DTOs.Requests;

public record SubmitExperienceProposalRequest(
    string? Title,
    string? Description,
    double? Latitude,
    double? Longitude,
    string? PricingType = null,
    decimal? Price = null,
    int? DurationMinutes = null,
    IReadOnlyList<ExperienceTimeSlotRequest?>? TimeSlots = null
);

public record ExperienceTimeSlotRequest(string? Day, TimeOnly? StartTime, TimeOnly? EndTime);
