
using Application.Services;
using Domain.Entities;
using FluentAssertions;
using Xunit;

namespace Domain.Tests;

/// <summary>
/// Tests for US14 - Public catalog integration.
///
/// AC05: Withdrawn and pending proposals are excluded from tourist consultation.
/// AC06: Public experiences expose position, average score and rating count.
/// AC07: Original repository order is preserved when ranking is disabled.
/// </summary>
public class US14_PublicCatalogRankingTests
{
    private readonly InMemoryItineraryRepository _itineraryRepository = new();
    private readonly InMemoryExperienceProposalRepository _proposalRepository;
    private readonly InMemoryExperiencePackageRepository _packageRepository;
    private readonly InMemoryExperienceRatingRepository _ratingRepository;

    private readonly Itinerary _itinerary;
    private readonly Guid _segmentId;

    private readonly PublicCatalogService _service;

    public US14_PublicCatalogRankingTests()
    {
        _proposalRepository =
            new InMemoryExperienceProposalRepository(_itineraryRepository);

        _packageRepository = new InMemoryExperiencePackageRepository(
            _itineraryRepository,
            _proposalRepository);

        _ratingRepository = new InMemoryExperienceRatingRepository();

        var itineraryResult = Itinerary.CreateDraft(
            "Test itinerary",
            "Culture",
            "Test description",
            "Italy",
            "editor-1");

        Assert.True(itineraryResult.IsSuccess);

        _itinerary = itineraryResult.Value!;

        _itinerary.AddStop(
            "First stop",
            "First stop description",
            43.9100,
            12.9130);

        _itinerary.AddStop(
            "Second stop",
            "Second stop description",
            43.9200,
            12.9230);

        _segmentId = Assert.Single(_itinerary.GetOrderedSegments()).Id;

        _itinerary.Publish();

        _itineraryRepository.Items.Add(_itinerary);

        var ratingService = new ExperienceRatingService(
            _proposalRepository,
            _ratingRepository,
            _itineraryRepository);

        var rankingService = new ExperienceRankingService(
            _itineraryRepository,
            _proposalRepository,
            _ratingRepository);

        _service = new PublicCatalogService(
            _itineraryRepository,
            _proposalRepository,
            _packageRepository,
            ratingService,
            rankingService);
    }

    [Fact]
    public async Task AC05_ShouldExcludeWithdrawnAndPendingProposals()
    {
        var approved = CreateApprovedProposal(
            "Approved",
            new DateTime(2026, 1, 1));

        var pending = CreateProposal("Pending");

        var withdrawn = CreateApprovedProposal(
            "Withdrawn",
            new DateTime(2026, 1, 2));

        withdrawn.Withdraw().IsSuccess.Should().BeTrue();

        var result = await _service.GetPublishedItineraryByIdAsync(
            _itinerary.Id);

        result.IsSuccess.Should().BeTrue();

        result.Value!.Experiences.Should().ContainSingle();

        result.Value.Experiences.Single().Id.Should().Be(approved.Id);

        result.Value.Experiences.Should()
            .NotContain(experience => experience.Id == pending.Id);

        result.Value.Experiences.Should()
            .NotContain(experience => experience.Id == withdrawn.Id);
    }

    [Fact]
    public async Task AC06_WithRankingEnabled_ShouldReturnPositionAndRatingSummary()
    {
        var lowerScore = CreateApprovedProposal(
            "Lower score",
            new DateTime(2026, 1, 1));

        var higherScore = CreateApprovedProposal(
            "Higher score",
            new DateTime(2026, 1, 2));

        AddRatings(lowerScore, 3, 4);

        AddRatings(higherScore, 5, 5, 4);

        var segment = _itinerary.GetSegmentById(_segmentId)!;
        segment.SetRankingEnabled(true);

        var result = await _service.GetPublishedItineraryByIdAsync(
            _itinerary.Id);

        result.IsSuccess.Should().BeTrue();

        var experiences = result.Value!.Experiences;

        experiences.Should().HaveCount(2);

        experiences[0].Id.Should().Be(higherScore.Id);
        experiences[0].Position.Should().Be(1);
        experiences[0].AverageScore.Should().Be(4.7m);
        experiences[0].RatingCount.Should().Be(3);

        experiences[1].Id.Should().Be(lowerScore.Id);
        experiences[1].Position.Should().Be(2);
        experiences[1].AverageScore.Should().Be(3.5m);
        experiences[1].RatingCount.Should().Be(2);
    }

    [Fact]
    public async Task AC07_WithRankingDisabled_ShouldPreserveRepositoryOrder()
    {
        var first = CreateApprovedProposal(
            "First experience",
            new DateTime(2026, 1, 1));

        var second = CreateApprovedProposal(
            "Second experience",
            new DateTime(2026, 1, 2));

        var third = CreateApprovedProposal(
            "Third experience",
            new DateTime(2026, 1, 3));

        AddRatings(first, 5, 5);
        AddRatings(second, 3, 3, 3);

        var repositoryOrder = (
            await _proposalRepository.GetByItineraryAsync(_itinerary.Id))
            .Where(proposal => proposal.State.IsSelectableByTourist)
            .Select(proposal => proposal.Id)
            .ToList();

        var result = await _service.GetPublishedItineraryByIdAsync(
            _itinerary.Id);

        result.IsSuccess.Should().BeTrue();

        var experiences = result.Value!.Experiences;

        experiences.Select(experience => experience.Id)
            .Should()
            .Equal(repositoryOrder);

        experiences.Should().HaveCount(3);

        experiences.Select(experience => experience.Position)
            .Should()
            .Equal(1, 2, 3);

        experiences.Single(experience => experience.Id == first.Id)
            .AverageScore.Should().Be(5m);

        experiences.Single(experience => experience.Id == first.Id)
            .RatingCount.Should().Be(2);

        experiences.Single(experience => experience.Id == second.Id)
            .AverageScore.Should().Be(3m);

        experiences.Single(experience => experience.Id == second.Id)
            .RatingCount.Should().Be(3);

        var unrated = experiences.Single(
            experience => experience.Id == third.Id);

        unrated.AverageScore.Should().BeNull();
        unrated.RatingCount.Should().Be(0);
    }

    private ExperienceProposal CreateProposal(string title)
    {
        var result = ExperienceProposal.Create(
            _itinerary.Id,
            _segmentId,
            "operator-1",
            title,
            $"{title} description",
            43.0,
            13.0);

        result.IsSuccess.Should().BeTrue();

        var proposal = result.Value!;

        _proposalRepository.Items.Add(proposal);

        return proposal;
    }

    private ExperienceProposal CreateApprovedProposal(
        string title,
        DateTime approvedAtUtc)
    {
        var proposal = CreateProposal(title);

        proposal.Approve(approvedAtUtc)
            .IsSuccess.Should().BeTrue();

        return proposal;
    }

    private void AddRatings(
        ExperienceProposal proposal,
        params int[] scores)
    {
        foreach (var score in scores)
        {
            var result = ExperienceRating.Create(
                proposal.Id,
                Guid.NewGuid(),
                score,
                null,
                DateTimeOffset.UtcNow);

            result.IsSuccess.Should().BeTrue();

            _ratingRepository.Items.Add(result.Value!);
        }
    }
}
