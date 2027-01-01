
using Application.DTOs.Requests;
using Application.Interfaces;
using Application.Services;
using Domain.Entities;
using Domain.States;
using FluentAssertions;
using Xunit;

namespace Domain.Tests;

/// <summary>
/// Tests for US13 AC01, AC04, AC05, AC06, AC07 and AC08
/// at Application Service level.
///
/// AC08: Ratings are anonymous and are not verified against an actual visit
/// or the uniqueness of the tourist, since the first version does not
/// provide bookings or tourist accounts.
/// </summary>
public class US13_ExperienceRatingServiceTests
{
    // Fixed clock used to make timestamps predictable in the tests.
    private sealed class TestClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() =>
            new(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);
    }

    // In-memory repositories used by the Service.
    private readonly InMemoryItineraryRepository _itineraryRepository = new();
    private readonly InMemoryExperienceProposalRepository _proposalRepository;
    private readonly InMemoryExperienceRatingRepository _ratingRepository = new();

    // Identifiers used by the tests.
    private readonly Guid _itineraryId;
    private readonly Guid _sessionId = Guid.NewGuid();

    // Fixed timestamp provided by the test clock.
    private readonly DateTimeOffset _now = new TestClock().GetUtcNow();

    // Service under test.
    private readonly ExperienceRatingService _service;

    // Approved experience proposal used by the tests.
    private readonly ExperienceProposal _proposal;

    public US13_ExperienceRatingServiceTests()
    {
        // Create an itinerary assigned to the responsible editor.
        var itinerary = Itinerary.CreateDraft(
            "Test Itinerary",
            "Nature",
            "Test Route",
            "Italy",
            "editor").Value!;

        _itineraryId = itinerary.Id;
        _itineraryRepository.Items.Add(itinerary);

        // Initialize the experience proposal repository.
        _proposalRepository =
            new InMemoryExperienceProposalRepository(_itineraryRepository);

        // Create an experience proposal and approve it.
        _proposal = ExperienceProposal.Create(
            _itineraryId,
            Guid.NewGuid(),
            "owner",
            "Test Experience",
            "Experience created for rating service tests",
            41,
            12,
            ExperiencePricingType.Paid,
            20m,
            cancellationDeadlineHours: 24).Value!;

        _proposal.Approve();

        // Add the approved proposal to the in-memory repository.
        _proposalRepository.Items.Add(_proposal);

        // Initialize the Service with the in-memory repositories
        // and the fixed test clock.
        _service = new ExperienceRatingService(
            _proposalRepository,
            _ratingRepository,
            _itineraryRepository,
            new TestClock());
    }

    [Fact]
    public async Task AC04_SameSessionRatingAgain_ShouldUpdateExistingRating()
    {
        var originalRating = ExperienceRating.Create(
            _proposal.Id,
            _sessionId,
            3,
            "Original comment",
            _now).Value!;

        _ratingRepository.Items.Add(originalRating);

        var originalRatingId = originalRating.Id;

        var request = new CreateExperienceRatingRequest(
            5,
            "Updated comment");

        var result = await _service.CreateOrUpdateRatingAsync(
            _itineraryId,
            _proposal.Id,
            _sessionId,
            request);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().NotBeNull();

        _ratingRepository.Items.Should().ContainSingle();

        _ratingRepository.Items.Single().Id.Should().Be(originalRatingId);
        result.Value!.Id.Should().Be(originalRatingId);

        _ratingRepository.Items.Single().Score.Should().Be(5);
        _ratingRepository.Items.Single().Comment.Should().Be("Updated comment");

        _ratingRepository.Items.Single().CreatedAtUtc.Should().Be(_now);

        _ratingRepository.SaveCount.Should().Be(1);
    }

    [Fact]
    public async Task AC04_DifferentSession_ShouldCreateSeparateRating()
    {
        var originalRating = ExperienceRating.Create(
            _proposal.Id,
            _sessionId,
            3,
            "First session comment",
            _now).Value!;

        _ratingRepository.Items.Add(originalRating);

        // AC08: A different anonymous session can submit another rating
        // for the same experience. The system does not verify whether
        // different sessions belong to different real-world tourists.
        var anotherSessionId = Guid.NewGuid();

        var request = new CreateExperienceRatingRequest(
            5,
            "Second session comment");

        var result = await _service.CreateOrUpdateRatingAsync(
            _itineraryId,
            _proposal.Id,
            anotherSessionId,
            request);

        result.IsSuccess.Should().BeTrue();

        _ratingRepository.Items.Should().HaveCount(2);

        originalRating.Score.Should().Be(3);
        originalRating.Comment.Should().Be("First session comment");

        _ratingRepository.Items.Should().ContainSingle(
            rating => rating.SessionId == anotherSessionId &&
                      rating.Score == 5 &&
                      rating.Comment == "Second session comment");

        _ratingRepository.SaveCount.Should().Be(1);
    }

    // ---------------------------------------------------------
    // US13 AC08 - Anonymous ratings without visit verification
    // ---------------------------------------------------------

    [Fact]
    public async Task AC08_ShouldAcceptRatingWithoutVerifyingActualVisit()
    {
        // AC08: No booking or actual visit verification is required.
        // The rating is accepted using only the anonymous session identifier.

        var request = new CreateExperienceRatingRequest(
            5,
            "Great experience");

        var result = await _service.CreateOrUpdateRatingAsync(
            _itineraryId,
            _proposal.Id,
            _sessionId,
            request);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().NotBeNull();

        _ratingRepository.Items.Should().ContainSingle();

        var savedRating = _ratingRepository.Items.Single();

        savedRating.ExperienceProposalId.Should().Be(_proposal.Id);
        savedRating.SessionId.Should().Be(_sessionId);
        savedRating.Score.Should().Be(5);
        savedRating.Comment.Should().Be("Great experience");

        _ratingRepository.SaveCount.Should().Be(1);
    }

    [Fact]
    public async Task AC05_SameSession_ShouldDeleteOwnRating()
    {
        var rating = ExperienceRating.Create(
            _proposal.Id,
            _sessionId,
            4,
            "My rating",
            _now).Value!;

        _ratingRepository.Items.Add(rating);

        var result = await _service.DeleteRatingAsync(
            _proposal.Id,
            _sessionId);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeTrue();

        _ratingRepository.Items.Should().BeEmpty();

        _ratingRepository.SaveCount.Should().Be(1);
    }

    [Fact]
    public async Task AC05_DifferentSession_ShouldNotDeleteAnotherSessionRating()
    {
        var originalRating = ExperienceRating.Create(
            _proposal.Id,
            _sessionId,
            4,
            "Original session rating",
            _now).Value!;

        _ratingRepository.Items.Add(originalRating);

        var anotherSessionId = Guid.NewGuid();

        var result = await _service.DeleteRatingAsync(
            _proposal.Id,
            anotherSessionId);

        result.IsFailure.Should().BeTrue();
        result.ErrorType.Should().Be(Domain.Common.ErrorType.NotFound);

        _ratingRepository.Items.Should().ContainSingle();

        _ratingRepository.Items.Single().Id.Should().Be(originalRating.Id);
        _ratingRepository.Items.Single().Score.Should().Be(4);
        _ratingRepository.Items.Single().Comment.Should().Be(
            "Original session rating");

        _ratingRepository.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task AC06_ExistingRatings_ShouldReturnAverageAndCount()
    {
        _ratingRepository.Items.Add(
            ExperienceRating.Create(
                _proposal.Id,
                Guid.NewGuid(),
                4,
                "Good experience",
                _now).Value!);

        _ratingRepository.Items.Add(
            ExperienceRating.Create(
                _proposal.Id,
                Guid.NewGuid(),
                5,
                "Excellent experience",
                _now).Value!);

        _ratingRepository.Items.Add(
            ExperienceRating.Create(
                _proposal.Id,
                Guid.NewGuid(),
                5,
                null,
                _now).Value!);

        var result = await _service.GetRatingSummaryAsync(_proposal.Id);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().NotBeNull();

        result.Value!.ExperienceProposalId.Should().Be(_proposal.Id);
        result.Value.AverageScore.Should().Be(4.7m);
        result.Value.RatingCount.Should().Be(3);
    }

    [Fact]
    public async Task AC06_NoRatings_ShouldReturnNullAverageAndZeroCount()
    {
        var result = await _service.GetRatingSummaryAsync(_proposal.Id);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().NotBeNull();

        result.Value!.ExperienceProposalId.Should().Be(_proposal.Id);
        result.Value.AverageScore.Should().BeNull();
        result.Value.RatingCount.Should().Be(0);
    }

    [Fact]
    public async Task AC06_RatingsFromOtherExperiences_ShouldNotBeIncluded()
    {
        _ratingRepository.Items.Add(
            ExperienceRating.Create(
                _proposal.Id,
                Guid.NewGuid(),
                4,
                null,
                _now).Value!);

        _ratingRepository.Items.Add(
            ExperienceRating.Create(
                _proposal.Id,
                Guid.NewGuid(),
                5,
                null,
                _now).Value!);

        var anotherExperienceId = Guid.NewGuid();

        _ratingRepository.Items.Add(
            ExperienceRating.Create(
                anotherExperienceId,
                Guid.NewGuid(),
                1,
                null,
                _now).Value!);

        var result = await _service.GetRatingSummaryAsync(_proposal.Id);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().NotBeNull();

        result.Value!.AverageScore.Should().Be(4.5m);
        result.Value.RatingCount.Should().Be(2);
    }

    // ---------------------------------------------------------
    // US13 AC07 - Comment moderation
    // ---------------------------------------------------------

    [Fact]
    public async Task AC07_ResponsibleEditor_ShouldHideCommentAndKeepScore()
    {
        var rating = ExperienceRating.Create(
            _proposal.Id,
            _sessionId,
            5,
            "Inappropriate comment",
            _now).Value!;

        _ratingRepository.Items.Add(rating);

        var reason = "  Inappropriate language  ";

        var result = await _service.HideCommentAsync(
            _itineraryId,
            _proposal.Id,
            rating.Id,
            "editor",
            reason);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().NotBeNull();

        rating.IsCommentHidden.Should().BeTrue();
        rating.CommentModerationReason.Should().Be("Inappropriate language");
        rating.CommentHiddenAtUtc.Should().Be(_now);

        // The original comment and score are preserved in the entity.
        rating.Comment.Should().Be("Inappropriate comment");
        rating.Score.Should().Be(5);

        // The response contains moderation information.
        result.Value!.IsCommentHidden.Should().BeTrue();
        result.Value.CommentModerationReason.Should().Be("Inappropriate language");
        result.Value.CommentHiddenAtUtc.Should().Be(_now);
        result.Value.Score.Should().Be(5);

        _ratingRepository.SaveCount.Should().Be(1);
    }

    [Fact]
    public async Task AC07_NotResponsibleEditor_ShouldNotHideComment()
    {
        var rating = ExperienceRating.Create(
            _proposal.Id,
            _sessionId,
            4,
            "Original comment",
            _now).Value!;

        _ratingRepository.Items.Add(rating);

        var result = await _service.HideCommentAsync(
            _itineraryId,
            _proposal.Id,
            rating.Id,
            "other-editor",
            "Inappropriate content");

        result.IsFailure.Should().BeTrue();
        result.ErrorType.Should().Be(Domain.Common.ErrorType.Forbidden);

        rating.IsCommentHidden.Should().BeFalse();
        rating.CommentModerationReason.Should().BeNull();
        rating.CommentHiddenAtUtc.Should().BeNull();

        rating.Comment.Should().Be("Original comment");
        rating.Score.Should().Be(4);

        _ratingRepository.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task AC07_EmptyReason_ShouldNotHideComment()
    {
        var rating = ExperienceRating.Create(
            _proposal.Id,
            _sessionId,
            4,
            "Original comment",
            _now).Value!;

        _ratingRepository.Items.Add(rating);

        var result = await _service.HideCommentAsync(
            _itineraryId,
            _proposal.Id,
            rating.Id,
            "editor",
            "   ");

        result.IsFailure.Should().BeTrue();

        rating.IsCommentHidden.Should().BeFalse();
        rating.CommentModerationReason.Should().BeNull();
        rating.CommentHiddenAtUtc.Should().BeNull();

        _ratingRepository.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task AC07_RatingWithoutComment_ShouldNotBeHidden()
    {
        var rating = ExperienceRating.Create(
            _proposal.Id,
            _sessionId,
            4,
            null,
            _now).Value!;

        _ratingRepository.Items.Add(rating);

        var result = await _service.HideCommentAsync(
            _itineraryId,
            _proposal.Id,
            rating.Id,
            "editor",
            "Inappropriate content");

        result.IsFailure.Should().BeTrue();

        rating.IsCommentHidden.Should().BeFalse();
        rating.CommentModerationReason.Should().BeNull();
        rating.CommentHiddenAtUtc.Should().BeNull();

        _ratingRepository.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task AC07_RatingNotFound_ShouldReturnNotFound()
    {
        var missingRatingId = Guid.NewGuid();

        var result = await _service.HideCommentAsync(
            _itineraryId,
            _proposal.Id,
            missingRatingId,
            "editor",
            "Inappropriate content");

        result.IsFailure.Should().BeTrue();
        result.ErrorType.Should().Be(Domain.Common.ErrorType.NotFound);

        _ratingRepository.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task AC07_HiddenComment_ShouldStillBeIncludedInRatingSummary()
    {
        var hiddenRating = ExperienceRating.Create(
            _proposal.Id,
            Guid.NewGuid(),
            5,
            "Inappropriate comment",
            _now).Value!;

        var visibleRating = ExperienceRating.Create(
            _proposal.Id,
            Guid.NewGuid(),
            3,
            "Visible comment",
            _now).Value!;

        _ratingRepository.Items.Add(hiddenRating);
        _ratingRepository.Items.Add(visibleRating);

        var hideResult = await _service.HideCommentAsync(
            _itineraryId,
            _proposal.Id,
            hiddenRating.Id,
            "editor",
            "Inappropriate content");

        hideResult.IsSuccess.Should().BeTrue();
        hiddenRating.IsCommentHidden.Should().BeTrue();

        var summaryResult = await _service.GetRatingSummaryAsync(_proposal.Id);

        summaryResult.IsSuccess.Should().BeTrue();
        summaryResult.Value.Should().NotBeNull();

        // Both scores must contribute to the average.
        summaryResult.Value!.RatingCount.Should().Be(2);
        summaryResult.Value.AverageScore.Should().Be(4m);
    }

    [Fact]
    public async Task AC07_HiddenComment_ShouldNotBeReturnedInResponse()
    {
        var rating = ExperienceRating.Create(
            _proposal.Id,
            Guid.NewGuid(),
            4,
            "Inappropriate comment",
            _now).Value!;

        _ratingRepository.Items.Add(rating);

        var result = await _service.HideCommentAsync(
            _itineraryId,
            _proposal.Id,
            rating.Id,
            "editor",
            "Inappropriate language");

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().NotBeNull();

        // The entity retains the original comment for moderation purposes.
        rating.Comment.Should().Be("Inappropriate comment");

        // The response must not expose the hidden comment.
        result.Value!.IsCommentHidden.Should().BeTrue();
        result.Value.Comment.Should().BeNull();

        // The score and moderation information remain available.
        result.Value.Score.Should().Be(4);
        result.Value.CommentModerationReason.Should().Be("Inappropriate language");
        result.Value.CommentHiddenAtUtc.Should().Be(_now);
    }

    /// <summary>
    /// In-memory implementation of IExperienceRatingRepository.
    /// </summary>
    private sealed class InMemoryExperienceRatingRepository
        : IExperienceRatingRepository
    {
        public readonly List<ExperienceRating> Items = new();

        public int SaveCount { get; private set; }

        public Task AddAsync(
            ExperienceRating rating,
            CancellationToken cancellationToken = default)
        {
            Items.Add(rating);
            return Task.CompletedTask;
        }

        public Task<ExperienceRating?> GetBySessionAsync(
            Guid experienceProposalId,
            Guid sessionId,
            CancellationToken cancellationToken = default)
        {
            var rating = Items.FirstOrDefault(
                item => item.ExperienceProposalId == experienceProposalId &&
                        item.SessionId == sessionId);

            return Task.FromResult(rating);
        }

        public Task<ExperienceRating?> GetByIdAsync(
            Guid experienceProposalId,
            Guid ratingId,
            CancellationToken cancellationToken = default)
        {
            var rating = Items.FirstOrDefault(
                item => item.ExperienceProposalId == experienceProposalId &&
                        item.Id == ratingId);

            return Task.FromResult(rating);
        }

        public Task<IReadOnlyList<ExperienceRating>> GetByExperienceProposalAsync(
            Guid experienceProposalId,
            CancellationToken cancellationToken = default)
        {
            IReadOnlyList<ExperienceRating> ratings = Items
                .Where(item => item.ExperienceProposalId == experienceProposalId)
                .ToList();

            return Task.FromResult(ratings);
        }

        public Task DeleteAsync(
            ExperienceRating rating,
            CancellationToken cancellationToken = default)
        {
            Items.Remove(rating);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(
            CancellationToken cancellationToken = default)
        {
            SaveCount++;
            return Task.CompletedTask;
        }
    }
}
