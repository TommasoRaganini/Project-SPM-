
using Domain.Entities;

namespace Application.DTOs.Responses;

/// <summary>
/// Response containing an anonymous tourist experience rating.
/// US13 AC01, AC04, AC07.
/// </summary>
public record ExperienceRatingResponse(
    Guid Id,
    Guid ExperienceProposalId,
    int Score,
    string? Comment,
    DateTimeOffset CreatedAtUtc,
    bool IsCommentHidden,
    string? CommentModerationReason,
    DateTimeOffset? CommentHiddenAtUtc)
{
    /// <summary>
    /// Creates the response from an ExperienceRating entity.
    /// </summary>
    public static ExperienceRatingResponse FromEntity(ExperienceRating rating) => new(
        rating.Id,
        rating.ExperienceProposalId,
        rating.Score,
        rating.IsCommentHidden ? null : rating.Comment,
        rating.CreatedAtUtc,
        rating.IsCommentHidden,
        rating.CommentModerationReason,
        rating.CommentHiddenAtUtc);
}
