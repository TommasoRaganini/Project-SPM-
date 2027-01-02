
using Domain.Common;

namespace Domain.Entities;

/// <summary>
/// Represents an anonymous tourist rating for an approved experience.
/// US13 AC01, AC02, AC03, AC04, AC07.
/// </summary>
public class ExperienceRating
{
    public const int MinScore = 1;
    public const int MaxScore = 5;
    public const int MaxCommentLength = 500;
    public const int MaxModerationReasonLength = 500;

    public Guid Id { get; private set; }
    public Guid ExperienceProposalId { get; private set; }
    public Guid SessionId { get; private set; }
    public int Score { get; private set; }
    public string? Comment { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }

    // AC07: Comment moderation information.
    public bool IsCommentHidden { get; private set; }
    public string? CommentModerationReason { get; private set; }
    public DateTimeOffset? CommentHiddenAtUtc { get; private set; }

    private ExperienceRating()
    {
    }

    public static Result<ExperienceRating> Create(
        Guid experienceProposalId,
        Guid sessionId,
        int score,
        string? comment,
        DateTimeOffset createdAtUtc)
    {
        var errors = ValidateRating(
            experienceProposalId,
            sessionId,
            score,
            comment);

        if (errors.Count > 0)
            return Result<ExperienceRating>.Failure(errors);

        return Result<ExperienceRating>.Success(new ExperienceRating
        {
            Id = Guid.NewGuid(),
            ExperienceProposalId = experienceProposalId,
            SessionId = sessionId,
            Score = score,
            Comment = comment,
            CreatedAtUtc = createdAtUtc,
            IsCommentHidden = false
        });
    }

    public Result<ExperienceRating> Update(
        int score,
        string? comment,
        DateTimeOffset updatedAtUtc)
    {
        var errors = ValidateRating(
            ExperienceProposalId,
            SessionId,
            score,
            comment);

        if (errors.Count > 0)
            return Result<ExperienceRating>.Failure(errors);

        var commentUnchanged = string.Equals(
            Comment?.Trim(),
            comment?.Trim(),
            StringComparison.OrdinalIgnoreCase);

        Score = score;
        Comment = comment;
        CreatedAtUtc = updatedAtUtc;

        // AC07: Keep moderation active if the tourist resubmits the same hidden comment.
        // Clear moderation only when the comment is actually changed or removed.
        if (!IsCommentHidden || !commentUnchanged)
        {
            IsCommentHidden = false;
            CommentModerationReason = null;
            CommentHiddenAtUtc = null;
        }

        return Result<ExperienceRating>.Success(this);
    }

    /// <summary>
    /// US13 AC07:
    /// Allows the competent editor to hide an inappropriate comment.
    /// The score is preserved and remains included in rating summaries.
    /// </summary>
    public Result<ExperienceRating> HideComment(
        string reason,
        DateTimeOffset hiddenAtUtc)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(Comment))
            errors.Add("There is no comment to hide.");

        if (string.IsNullOrWhiteSpace(reason))
            errors.Add("A moderation reason is required.");
        else if (reason.Trim().Length > MaxModerationReasonLength)
            errors.Add($"Moderation reason cannot exceed {MaxModerationReasonLength} characters.");

        if (errors.Count > 0)
            return Result<ExperienceRating>.Failure(errors);

        IsCommentHidden = true;
        CommentModerationReason = reason.Trim();
        CommentHiddenAtUtc = hiddenAtUtc;

        return Result<ExperienceRating>.Success(this);
    }

    private static List<string> ValidateRating(
        Guid experienceProposalId,
        Guid sessionId,
        int score,
        string? comment)
    {
        var errors = new List<string>();

        if (experienceProposalId == Guid.Empty)
            errors.Add("Experience proposal identifier is required.");

        if (sessionId == Guid.Empty)
            errors.Add("Anonymous session identifier is required.");

        if (score < MinScore || score > MaxScore)
            errors.Add("Score must be an integer between 1 and 5.");

        if (comment != null && comment.Length > MaxCommentLength)
            errors.Add("Comment cannot exceed 500 characters.");

        return errors;
    }
}
