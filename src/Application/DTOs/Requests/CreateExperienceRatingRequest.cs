
namespace Application.DTOs.Requests;

/// <summary>
/// Request for creating or updating an anonymous experience rating.
/// US13 AC01, AC02, AC03.
/// </summary>
public record CreateExperienceRatingRequest(
    int? Score,
    string? Comment);
