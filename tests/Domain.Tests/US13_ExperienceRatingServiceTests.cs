using Application.DTOs.Requests;
using Application.Services;
using Domain.Common;
using Domain.Entities;
using Domain.States;
using FluentAssertions;
using Xunit;

namespace Domain.Tests;

/// <summary>
/// Tests for US13 AC01-AC08 at Application Service level.
/// </summary>
public class US13_ExperienceRatingServiceTests
{
    private sealed class TestClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() =>
            new(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);
    }

    private readonly InMemoryItineraryRepository _itineraryRepository = new();
    private readonly InMemoryExperienceProposalRepository _proposalRepository;
    private readonly InMemoryExperienceRatingRepository _ratingRepository = new();

    private readonly Guid _itineraryId;
    private readonly Guid _sessionId = Guid.NewGuid();
    private readonly DateTimeOffset _now = new TestClock().GetUtcNow();
    private readonly ExperienceRatingService _service;
    private readonly ExperienceProposal _proposal;

    public US13_ExperienceRatingServiceTests()
    {
        var itinerary = Itinerary.CreateDraft(
            "Test Itinerary",
            "Nature",
            "Test Route",
            "Italy",
            "editor").Value!;

        _itineraryId = itinerary.Id;
        _itineraryRepository.Items.Add(itinerary);

        _proposalRepository = new InMemoryExperienceProposalRepository(_itineraryRepository);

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
        _proposalRepository.Items.Add(_proposal);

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
            _proposal.Id, _sessionId, 3, "Original comment", _now).Value!;
        _ratingRepository.Items.Add(originalRating);
        var originalRatingId = originalRating.Id;

        var result = await _service.CreateOrUpdateRatingAsync(
            _itineraryId,
            _proposal.Id,
            _sessionId,
            new CreateExperienceRatingRequest(5, "Updated comment"));

        result.IsSuccess.Should().BeTrue();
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
            _proposal.Id, _sessionId, 3, "First session comment", _now).Value!;
        _ratingRepository.Items.Add(originalRating);

        var anotherSessionId = Guid.NewGuid();
        var result = await _service.CreateOrUpdateRatingAsync(
            _itineraryId,
            _proposal.Id,
            anotherSessionId,
            new CreateExperienceRatingRequest(5, "Second session comment"));

        result.IsSuccess.Should().BeTrue();
        _ratingRepository.Items.Should().HaveCount(2);
        originalRating.Score.Should().Be(3);
        _ratingRepository.Items.Should().ContainSingle(
            rating => rating.SessionId == anotherSessionId &&
                      rating.Score == 5 &&
                      rating.Comment == "Second session comment");
        _ratingRepository.SaveCount.Should().Be(1);
    }

    [Fact]
    public async Task AC08_ShouldAcceptRatingWithoutVerifyingActualVisit()
    {
        var result = await _service.CreateOrUpdateRatingAsync(
            _itineraryId,
            _proposal.Id,
            _sessionId,
            new CreateExperienceRatingRequest(5, "Great experience"));

        result.IsSuccess.Should().BeTrue();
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
            _proposal.Id, _sessionId, 4, "My rating", _now).Value!;
        _ratingRepository.Items.Add(rating);

        var result = await _service.DeleteRatingAsync(_itineraryId, _proposal.Id, _sessionId);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeTrue();
        _ratingRepository.Items.Should().BeEmpty();
        _ratingRepository.SaveCount.Should().Be(1);
    }

    [Fact]
    public async Task AC05_EmptySession_ShouldReturnValidationFailure()
    {
        var result = await _service.DeleteRatingAsync(_itineraryId, _proposal.Id, Guid.Empty);

        result.IsFailure.Should().BeTrue();
        result.ErrorType.Should().Be(ErrorType.Validation);
        _ratingRepository.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task AC05_WrongItinerary_ShouldReturnNotFound()
    {
        var rating = ExperienceRating.Create(
            _proposal.Id, _sessionId, 4, "My rating", _now).Value!;
        _ratingRepository.Items.Add(rating);

        var result = await _service.DeleteRatingAsync(Guid.NewGuid(), _proposal.Id, _sessionId);

        result.IsFailure.Should().BeTrue();
        result.ErrorType.Should().Be(ErrorType.NotFound);
        _ratingRepository.Items.Should().ContainSingle();
        _ratingRepository.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task AC05_DifferentSession_ShouldNotDeleteAnotherSessionRating()
    {
        var originalRating = ExperienceRating.Create(
            _proposal.Id, _sessionId, 4, "Original session rating", _now).Value!;
        _ratingRepository.Items.Add(originalRating);

        var result = await _service.DeleteRatingAsync(_itineraryId, _proposal.Id, Guid.NewGuid());

        result.IsFailure.Should().BeTrue();
        result.ErrorType.Should().Be(ErrorType.NotFound);
        _ratingRepository.Items.Should().ContainSingle();
        _ratingRepository.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task GetRatings_ShouldMaskHiddenCommentsAndValidateProposal()
    {
        var visible = ExperienceRating.Create(
            _proposal.Id, Guid.NewGuid(), 5, "Great", _now).Value!;
        var hidden = ExperienceRating.Create(
            _proposal.Id, Guid.NewGuid(), 2, "Offensive", _now.AddMinutes(5)).Value!;
        hidden.HideComment("Policy violation", _now.AddMinutes(10));

        _ratingRepository.Items.Add(visible);
        _ratingRepository.Items.Add(hidden);

        var result = await _service.GetRatingsAsync(_itineraryId, _proposal.Id);
        result.IsSuccess.Should().BeTrue();
        result.Value!.Should().HaveCount(2);

        var hiddenDto = result.Value!.Single(r => r.Id == hidden.Id);
        hiddenDto.IsCommentHidden.Should().BeTrue();
        hiddenDto.Comment.Should().BeNull();
        hiddenDto.CommentModerationReason.Should().Be("Policy violation");

        var visibleDto = result.Value!.Single(r => r.Id == visible.Id);
        visibleDto.Comment.Should().Be("Great");

        var wrongItinerary = await _service.GetRatingsAsync(Guid.NewGuid(), _proposal.Id);
        wrongItinerary.IsFailure.Should().BeTrue();
        wrongItinerary.ErrorType.Should().Be(ErrorType.NotFound);
    }

    [Fact]
    public async Task AC06_ExistingRatings_ShouldReturnAverageAndCount()
    {
        _ratingRepository.Items.Add(ExperienceRating.Create(_proposal.Id, Guid.NewGuid(), 4, "Good", _now).Value!);
        _ratingRepository.Items.Add(ExperienceRating.Create(_proposal.Id, Guid.NewGuid(), 5, "Excellent", _now).Value!);
        _ratingRepository.Items.Add(ExperienceRating.Create(_proposal.Id, Guid.NewGuid(), 5, null, _now).Value!);

        var result = await _service.GetRatingSummaryAsync(_itineraryId, _proposal.Id);

        result.IsSuccess.Should().BeTrue();
        result.Value!.ExperienceProposalId.Should().Be(_proposal.Id);
        result.Value.AverageScore.Should().Be(4.7m);
        result.Value.RatingCount.Should().Be(3);
    }

    [Fact]
    public async Task AC06_NoRatings_ShouldReturnNullAverageAndZeroCount()
    {
        var result = await _service.GetRatingSummaryAsync(_itineraryId, _proposal.Id);

        result.IsSuccess.Should().BeTrue();
        result.Value!.ExperienceProposalId.Should().Be(_proposal.Id);
        result.Value.AverageScore.Should().BeNull();
        result.Value.RatingCount.Should().Be(0);
    }

    [Fact]
    public async Task AC06_MissingOrMismatchedItinerary_ShouldReturnNotFound()
    {
        var wrongItinerary = await _service.GetRatingSummaryAsync(Guid.NewGuid(), _proposal.Id);
        wrongItinerary.IsFailure.Should().BeTrue();
        wrongItinerary.ErrorType.Should().Be(ErrorType.NotFound);

        var missingProposal = await _service.GetRatingSummaryAsync(_itineraryId, Guid.NewGuid());
        missingProposal.IsFailure.Should().BeTrue();
        missingProposal.ErrorType.Should().Be(ErrorType.NotFound);
    }

    [Fact]
    public async Task AC06_RatingsFromOtherExperiences_ShouldNotBeIncluded()
    {
        _ratingRepository.Items.Add(ExperienceRating.Create(_proposal.Id, Guid.NewGuid(), 4, null, _now).Value!);
        _ratingRepository.Items.Add(ExperienceRating.Create(_proposal.Id, Guid.NewGuid(), 5, null, _now).Value!);
        _ratingRepository.Items.Add(ExperienceRating.Create(Guid.NewGuid(), Guid.NewGuid(), 1, null, _now).Value!);

        var result = await _service.GetRatingSummaryAsync(_itineraryId, _proposal.Id);

        result.IsSuccess.Should().BeTrue();
        result.Value!.AverageScore.Should().Be(4.5m);
        result.Value.RatingCount.Should().Be(2);
    }

    [Fact]
    public async Task AC07_ResponsibleEditor_ShouldHideCommentAndKeepScore()
    {
        var rating = ExperienceRating.Create(
            _proposal.Id, _sessionId, 5, "Inappropriate comment", _now).Value!;
        _ratingRepository.Items.Add(rating);

        var result = await _service.HideCommentAsync(
            _itineraryId, _proposal.Id, rating.Id, "editor", "  Inappropriate language  ");

        result.IsSuccess.Should().BeTrue();
        rating.IsCommentHidden.Should().BeTrue();
        rating.CommentModerationReason.Should().Be("Inappropriate language");
        rating.CommentHiddenAtUtc.Should().Be(_now);
        rating.Comment.Should().Be("Inappropriate comment");
        rating.Score.Should().Be(5);
        result.Value!.IsCommentHidden.Should().BeTrue();
        result.Value.Comment.Should().BeNull();
        result.Value.CommentModerationReason.Should().Be("Inappropriate language");
        _ratingRepository.SaveCount.Should().Be(1);
    }

    [Fact]
    public async Task AC07_NotResponsibleEditor_ShouldNotHideComment()
    {
        var rating = ExperienceRating.Create(
            _proposal.Id, _sessionId, 4, "Original comment", _now).Value!;
        _ratingRepository.Items.Add(rating);

        var result = await _service.HideCommentAsync(
            _itineraryId, _proposal.Id, rating.Id, "other-editor", "Inappropriate content");

        result.IsFailure.Should().BeTrue();
        result.ErrorType.Should().Be(ErrorType.Forbidden);
        rating.IsCommentHidden.Should().BeFalse();
        _ratingRepository.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task AC07_CrossItineraryIdor_ShouldBeBlockedWithNotFound()
    {
        var otherItinerary = Itinerary.CreateDraft(
            "Other Itinerary", "Art", "Other Route", "Italy", "other-editor").Value!;
        _itineraryRepository.Items.Add(otherItinerary);

        var otherProposal = ExperienceProposal.Create(
            otherItinerary.Id, Guid.NewGuid(), "owner", "Other Exp", "Desc", 41, 12).Value!;
        otherProposal.Approve();
        _proposalRepository.Items.Add(otherProposal);

        var otherRating = ExperienceRating.Create(
            otherProposal.Id, Guid.NewGuid(), 2, "Comment on B", _now).Value!;
        _ratingRepository.Items.Add(otherRating);

        // Editor of Itinerary A attempts to hide a comment belonging to Itinerary B.
        var result = await _service.HideCommentAsync(
            _itineraryId, otherProposal.Id, otherRating.Id, "editor", "Trying IDOR");

        result.IsFailure.Should().BeTrue();
        result.ErrorType.Should().Be(ErrorType.NotFound);
        otherRating.IsCommentHidden.Should().BeFalse();
        _ratingRepository.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task AC07_EmptyReason_ShouldNotHideComment()
    {
        var rating = ExperienceRating.Create(
            _proposal.Id, _sessionId, 4, "Original comment", _now).Value!;
        _ratingRepository.Items.Add(rating);

        var result = await _service.HideCommentAsync(
            _itineraryId, _proposal.Id, rating.Id, "editor", "   ");

        result.IsFailure.Should().BeTrue();
        rating.IsCommentHidden.Should().BeFalse();
        _ratingRepository.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task AC07_RatingWithoutComment_ShouldNotBeHidden()
    {
        var rating = ExperienceRating.Create(
            _proposal.Id, _sessionId, 4, null, _now).Value!;
        _ratingRepository.Items.Add(rating);

        var result = await _service.HideCommentAsync(
            _itineraryId, _proposal.Id, rating.Id, "editor", "Inappropriate content");

        result.IsFailure.Should().BeTrue();
        rating.IsCommentHidden.Should().BeFalse();
        _ratingRepository.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task AC07_RatingNotFound_ShouldReturnNotFound()
    {
        var result = await _service.HideCommentAsync(
            _itineraryId, _proposal.Id, Guid.NewGuid(), "editor", "Inappropriate content");

        result.IsFailure.Should().BeTrue();
        result.ErrorType.Should().Be(ErrorType.NotFound);
        _ratingRepository.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task AC07_HiddenComment_ShouldStillBeIncludedInRatingSummary()
    {
        var hiddenRating = ExperienceRating.Create(
            _proposal.Id, Guid.NewGuid(), 5, "Inappropriate comment", _now).Value!;
        var visibleRating = ExperienceRating.Create(
            _proposal.Id, Guid.NewGuid(), 3, "Visible comment", _now).Value!;

        _ratingRepository.Items.Add(hiddenRating);
        _ratingRepository.Items.Add(visibleRating);

        var hideResult = await _service.HideCommentAsync(
            _itineraryId, _proposal.Id, hiddenRating.Id, "editor", "Inappropriate content");
        hideResult.IsSuccess.Should().BeTrue();

        var summaryResult = await _service.GetRatingSummaryAsync(_itineraryId, _proposal.Id);
        summaryResult.IsSuccess.Should().BeTrue();
        summaryResult.Value!.RatingCount.Should().Be(2);
        summaryResult.Value.AverageScore.Should().Be(4m);
    }
}
