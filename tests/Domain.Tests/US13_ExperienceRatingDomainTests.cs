
using Domain.Entities;
using FluentAssertions;
using Xunit;

namespace Domain.Tests;

/// <summary>
/// Tests for US13 AC01, AC02, AC03 and AC04.
///
/// AC01:
/// A tourist can rate an approved experience with an integer score
/// between 1 and 5 and an optional comment, without registering.
///
/// AC02:
/// Ratings with missing identifiers or scores outside the valid range
/// must be rejected.
///
/// AC03:
/// The comment is optional and, when provided, cannot exceed
/// 500 characters.
///
/// AC04:
/// When the same anonymous session rates the same experience again,
/// the existing rating is updated instead of creating a new one.
/// </summary>
public class ExperienceRatingTests
{
    // Identifier of the experience proposal associated with the rating.
    // A valid identifier is generated for the tests.
    private readonly Guid _experienceProposalId = Guid.NewGuid();

    // Identifier of the anonymous tourist session.
    // It allows the rating to be associated with the same session.
    private readonly Guid _sessionId = Guid.NewGuid();

    // Fixed timestamp used by the tests to verify that the creation
    // date is correctly stored in the rating.
    private readonly DateTimeOffset _now =
        new(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// US13 AC01:
    /// Verifies that a tourist can create a rating with every valid
    /// integer score between 1 and 5 without providing a comment.
    ///
    /// The tourist does not need to register to create the rating.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void AC01_TouristCanRateExperienceWithValidScore(int score)
    {
        // Create a rating using a valid experience identifier,
        // a valid anonymous session identifier and the supplied score.
        // The comment is null because it is optional.
        var result = ExperienceRating.Create(
            _experienceProposalId,
            _sessionId,
            score,
            null,
            _now);

        // A rating with a valid score should be created successfully.
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().NotBeNull();

        // The rating must be associated with the correct experience.
        result.Value!.ExperienceProposalId.Should().Be(_experienceProposalId);

        // The rating must be associated with the correct anonymous session.
        result.Value.SessionId.Should().Be(_sessionId);

        // The stored score must match the value provided by the tourist.
        result.Value.Score.Should().Be(score);

        // The comment is optional and can therefore be null.
        result.Value.Comment.Should().BeNull();

        // The creation timestamp must be preserved.
        result.Value.CreatedAtUtc.Should().Be(_now);
    }

    /// <summary>
    /// US13 AC01:
    /// Verifies that a tourist can create a rating with a valid score
    /// and an optional text comment.
    /// </summary>
    [Fact]
    public void AC01_TouristCanRateExperienceWithOptionalComment()
    {
        // Example of a comment provided by the tourist.
        const string comment = "A wonderful tourist experience!";

        // Create a rating with a valid score and a non-null comment.
        var result = ExperienceRating.Create(
            _experienceProposalId,
            _sessionId,
            5,
            comment,
            _now);

        // The rating should be created successfully.
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().NotBeNull();

        // The score must be stored correctly.
        result.Value!.Score.Should().Be(5);

        // The optional comment must be stored without modifications.
        result.Value.Comment.Should().Be(comment);
    }

    /// <summary>
    /// US13 AC02:
    /// Verifies that a rating cannot be created when the score
    /// is lower than the minimum allowed value or higher than the maximum.
    ///
    /// The only valid scores are integers from 1 to 5.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(6)]
    [InlineData(10)]
    public void AC02_RatingWithInvalidScore_ShouldFail(int score)
    {
        // Attempt to create a rating using a score outside the valid range.
        var result = ExperienceRating.Create(
            _experienceProposalId,
            _sessionId,
            score,
            null,
            _now);

        // A score outside the range 1-5 must cause validation failure.
        result.IsFailure.Should().BeTrue();

        // The result must report the specific score validation error.
        result.Errors.Should().Contain(
            "Score must be an integer between 1 and 5.");
    }

    /// <summary>
    /// US13 AC02:
    /// Verifies that a rating cannot be created without an experience identifier.
    ///
    /// An experience proposal identifier is mandatory.
    /// </summary>
    [Fact]
    public void AC02_RatingWithoutExperienceProposalId_ShouldFail()
    {
        // Guid.Empty represents a missing experience proposal identifier.
        var result = ExperienceRating.Create(
            Guid.Empty,
            _sessionId,
            4,
            null,
            _now);

        // The rating must not be created without an experience identifier.
        result.IsFailure.Should().BeTrue();

        // The result must contain the corresponding validation error.
        result.Errors.Should().Contain(
            "Experience proposal identifier is required.");
    }

    /// <summary>
    /// US13 AC02:
    /// Verifies that a rating cannot be created without an anonymous session identifier.
    ///
    /// The session identifier is required to associate the rating
    /// with the anonymous tourist session.
    /// </summary>
    [Fact]
    public void AC02_RatingWithoutSessionId_ShouldFail()
    {
        // Guid.Empty represents a missing anonymous session identifier.
        var result = ExperienceRating.Create(
            _experienceProposalId,
            Guid.Empty,
            4,
            null,
            _now);

        // The rating must not be created without a session identifier.
        result.IsFailure.Should().BeTrue();

        // The result must contain the corresponding validation error.
        result.Errors.Should().Contain(
            "Anonymous session identifier is required.");
    }

    /// <summary>
    /// US13 AC03:
    /// Verifies that a comment containing exactly 500 characters
    /// is accepted when creating a rating.
    ///
    /// The maximum permitted comment length is 500 characters,
    /// so a comment at the limit must be valid.
    /// </summary>
    [Fact]
    public void AC03_CommentWith500Characters_ShouldSucceed()
    {
        // Create a comment containing exactly the maximum allowed
        // number of characters.
        var comment = new string('A', 500);

        // Attempt to create a rating with the comment at the limit.
        var result = ExperienceRating.Create(
            _experienceProposalId,
            _sessionId,
            5,
            comment,
            _now);

        // A comment of exactly 500 characters must be accepted.
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().NotBeNull();

        // Verify that the complete comment has been stored.
        result.Value!.Comment.Should().Be(comment);

        // Verify that the stored comment contains exactly 500 characters.
        result.Value.Comment.Should().HaveLength(500);
    }

    /// <summary>
    /// US13 AC03:
    /// Verifies that a comment containing 501 characters
    /// is rejected when creating a rating.
    ///
    /// A comment cannot exceed the maximum permitted length of 500 characters.
    /// </summary>
    [Fact]
    public void AC03_CommentWith501Characters_ShouldFail()
    {
        // Create a comment containing one character more
        // than the maximum allowed length.
        var comment = new string('A', 501);

        // Attempt to create a rating with a comment that exceeds the limit.
        var result = ExperienceRating.Create(
            _experienceProposalId,
            _sessionId,
            5,
            comment,
            _now);

        // The rating must be rejected because the comment is too long.
        result.IsFailure.Should().BeTrue();

        // Verify that the result contains the specific AC03 validation error.
        result.Errors.Should().Contain(
            "Comment cannot exceed 500 characters.");
    }

    /// <summary>
    /// US13 AC04:
    /// Verifies that an existing rating can be updated with a new score
    /// and a new comment.
    ///
    /// The rating must retain its original identity, experience identifier
    /// and anonymous session identifier.
    /// </summary>
    [Fact]
    public void AC04_ExistingRatingCanBeUpdated()
    {
        // Create the original rating for the experience and anonymous session.
        var creationResult = ExperienceRating.Create(
            _experienceProposalId,
            _sessionId,
            3,
            "The original comment",
            _now);

        // Verify that the original rating was created successfully.
        creationResult.IsSuccess.Should().BeTrue();
        creationResult.Value.Should().NotBeNull();

        var rating = creationResult.Value!;

        // Store the original identifiers to verify that they do not change.
        var originalId = rating.Id;
        var originalExperienceProposalId = rating.ExperienceProposalId;
        var originalSessionId = rating.SessionId;

        // Define a later timestamp for the update.
        var updatedAt = _now.AddHours(1);

        // Update the existing rating with a new score and comment.
        var updateResult = rating.Update(
            5,
            "The updated comment",
            updatedAt);

        // The update should complete successfully.
        updateResult.IsSuccess.Should().BeTrue();
        updateResult.Value.Should().NotBeNull();

        // The existing rating identifier must remain unchanged.
        rating.Id.Should().Be(originalId);

        // The associated experience must remain unchanged.
        rating.ExperienceProposalId.Should().Be(originalExperienceProposalId);

        // The anonymous session identifier must remain unchanged.
        rating.SessionId.Should().Be(originalSessionId);

        // The score must contain the new value.
        rating.Score.Should().Be(5);

        // The comment must contain the new text.
        rating.Comment.Should().Be("The updated comment");

        // The timestamp must reflect the update time.
        rating.CreatedAtUtc.Should().Be(updatedAt);
    }

    /// <summary>
    /// US13 AC04:
    /// Verifies that updating a rating with a new valid score
    /// and no comment removes the previous comment.
    ///
    /// The comment is optional, so null is a valid updated value.
    /// </summary>
    [Fact]
    public void AC04_ExistingRatingCanBeUpdatedWithoutComment()
    {
        // Create an initial rating containing a comment.
        var creationResult = ExperienceRating.Create(
            _experienceProposalId,
            _sessionId,
            3,
            "The original comment",
            _now);

        // Verify that the original rating was created successfully.
        creationResult.IsSuccess.Should().BeTrue();
        creationResult.Value.Should().NotBeNull();

        var rating = creationResult.Value!;

        // Update the rating with a new score and a null comment.
        var updateResult = rating.Update(
            4,
            null,
            _now.AddHours(1));

        // The update should be successful because the comment is optional.
        updateResult.IsSuccess.Should().BeTrue();

        // The score must be updated.
        rating.Score.Should().Be(4);

        // The previous comment must be removed.
        rating.Comment.Should().BeNull();
    }

    /// <summary>
    /// US13 AC04:
    /// Verifies that an update with an invalid score is rejected.
    ///
    /// The existing rating must remain unchanged when validation fails.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public void AC04_UpdateWithInvalidScore_ShouldFail(int invalidScore)
    {
        // Create an existing rating with valid values.
        var creationResult = ExperienceRating.Create(
            _experienceProposalId,
            _sessionId,
            3,
            "Original comment",
            _now);

        creationResult.IsSuccess.Should().BeTrue();
        var rating = creationResult.Value!;

        // Attempt to update the rating using an invalid score.
        var updateResult = rating.Update(
            invalidScore,
            "Updated comment",
            _now.AddHours(1));

        // The update must fail because the score is outside the valid range.
        updateResult.IsFailure.Should().BeTrue();

        // Verify that the score validation error is returned.
        updateResult.Errors.Should().Contain(
            "Score must be an integer between 1 and 5.");

        // Verify that the original score and comment have not changed.
        rating.Score.Should().Be(3);
        rating.Comment.Should().Be("Original comment");

        // Verify that the original timestamp has not changed.
        rating.CreatedAtUtc.Should().Be(_now);
    }

    /// <summary>
    /// US13 AC04:
    /// Verifies that an update with a comment longer than 500 characters
    /// is rejected.
    ///
    /// The existing rating must remain unchanged when validation fails.
    /// </summary>
    [Fact]
    public void AC04_UpdateWith501CharacterComment_ShouldFail()
    {
        // Create an existing rating with valid values.
        var creationResult = ExperienceRating.Create(
            _experienceProposalId,
            _sessionId,
            3,
            "Original comment",
            _now);

        creationResult.IsSuccess.Should().BeTrue();
        var rating = creationResult.Value!;

        // Create a comment that exceeds the maximum permitted length.
        var invalidComment = new string('A', 501);

        // Attempt to update the rating with the invalid comment.
        var updateResult = rating.Update(
            5,
            invalidComment,
            _now.AddHours(1));

        // The update must fail because the comment exceeds 500 characters.
        updateResult.IsFailure.Should().BeTrue();

        // Verify that the comment validation error is returned.
        updateResult.Errors.Should().Contain(
            "Comment cannot exceed 500 characters.");

        // Verify that the original score and comment have not changed.
        rating.Score.Should().Be(3);
        rating.Comment.Should().Be("Original comment");

        // Verify that the original timestamp has not changed.
        rating.CreatedAtUtc.Should().Be(_now);
    }

    // ---------------------------------------------------------
    // US13 AC07 - Moderation rules & bypass prevention
    // ---------------------------------------------------------

    [Fact]
    public void AC07_HideComment_WithValidReason_ShouldHideAndTrimReason()
    {
        var rating = ExperienceRating.Create(
            _experienceProposalId, _sessionId, 4, "Bad text", _now).Value!;

        var hiddenAt = _now.AddMinutes(10);
        var result = rating.HideComment("  Offensive language  ", hiddenAt);

        result.IsSuccess.Should().BeTrue();
        rating.IsCommentHidden.Should().BeTrue();
        rating.CommentModerationReason.Should().Be("Offensive language");
        rating.CommentHiddenAtUtc.Should().Be(hiddenAt);
        rating.Score.Should().Be(4);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void AC07_HideComment_WithEmptyReason_ShouldFail(string reason)
    {
        var rating = ExperienceRating.Create(
            _experienceProposalId, _sessionId, 4, "Bad text", _now).Value!;

        var result = rating.HideComment(reason, _now.AddMinutes(10));

        result.IsFailure.Should().BeTrue();
        result.Errors.Should().Contain("A moderation reason is required.");
        rating.IsCommentHidden.Should().BeFalse();
    }

    [Fact]
    public void AC07_HideComment_WithReasonOver500Characters_ShouldFail()
    {
        var rating = ExperienceRating.Create(
            _experienceProposalId, _sessionId, 4, "Bad text", _now).Value!;

        var result = rating.HideComment(new string('R', 501), _now.AddMinutes(10));

        result.IsFailure.Should().BeTrue();
        result.Errors.Should().Contain("Moderation reason cannot exceed 500 characters.");
        rating.IsCommentHidden.Should().BeFalse();
    }

    [Fact]
    public void AC07_HideComment_WithoutComment_ShouldFail()
    {
        var rating = ExperienceRating.Create(
            _experienceProposalId, _sessionId, 4, null, _now).Value!;

        var result = rating.HideComment("No comment present", _now.AddMinutes(10));

        result.IsFailure.Should().BeTrue();
        result.Errors.Should().Contain("There is no comment to hide.");
        rating.IsCommentHidden.Should().BeFalse();
    }

    [Fact]
    public void AC07_UpdateKeepingSameHiddenComment_ShouldPreserveModeration()
    {
        var rating = ExperienceRating.Create(
            _experienceProposalId, _sessionId, 3, "Hidden comment", _now).Value!;
        var hiddenAt = _now.AddMinutes(5);
        rating.HideComment("Inappropriate", hiddenAt).IsSuccess.Should().BeTrue();

        var updateResult = rating.Update(5, "  hidden comment  ", _now.AddMinutes(10));

        updateResult.IsSuccess.Should().BeTrue();
        rating.Score.Should().Be(5);
        rating.IsCommentHidden.Should().BeTrue();
        rating.CommentModerationReason.Should().Be("Inappropriate");
        rating.CommentHiddenAtUtc.Should().Be(hiddenAt);
    }

    [Theory]
    [InlineData("Polite new comment")]
    [InlineData(null)]
    public void AC07_UpdateWithDifferentOrNullComment_ShouldClearModeration(string? newComment)
    {
        var rating = ExperienceRating.Create(
            _experienceProposalId, _sessionId, 3, "Hidden comment", _now).Value!;
        rating.HideComment("Inappropriate", _now.AddMinutes(5)).IsSuccess.Should().BeTrue();

        var updateResult = rating.Update(4, newComment, _now.AddMinutes(10));

        updateResult.IsSuccess.Should().BeTrue();
        rating.Score.Should().Be(4);
        rating.Comment.Should().Be(newComment);
        rating.IsCommentHidden.Should().BeFalse();
        rating.CommentModerationReason.Should().BeNull();
        rating.CommentHiddenAtUtc.Should().BeNull();
    }
}
