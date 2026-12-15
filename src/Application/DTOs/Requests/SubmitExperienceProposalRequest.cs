namespace Application.DTOs.Requests;

public record SubmitExperienceProposalRequest(
    string? Title,
    string? Description,
    double? Latitude,
    double? Longitude,
    string? PricingType = "Free",
    decimal? Price = null,
    int? DurationMinutes = null
);
