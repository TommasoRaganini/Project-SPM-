namespace Application.DTOs.Responses;

/// <summary>
/// Response containing the rating summary of an experience.
/// US13 AC06:
/// - Returns the average score rounded to one decimal place.
/// - Returns the total number of ratings.
/// - If no ratings exist, the average score is null
///   and the rating count is zero.
/// </summary>
public record ExperienceRatingSummaryResponse(
    Guid ExperienceProposalId,
    decimal? AverageScore,
    int RatingCount);