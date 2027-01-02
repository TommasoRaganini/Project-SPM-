namespace Application.DTOs.Responses;

/// <summary>
/// Represents an experience in the segment ranking.
/// US14 AC02, AC03, AC04:
/// - Includes the ranking position.
/// - Includes the average rating and number of ratings.
/// - A null average score indicates that the experience has no ratings.
/// </summary>
public record ExperienceRankingItemResponse(
    int Position,
    Guid ExperienceProposalId,
    string Title,
    decimal? AverageScore,
    int RatingCount);