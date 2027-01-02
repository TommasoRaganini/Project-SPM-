using Application.Services;
using Domain.Entities;
using Domain.States;
using FluentAssertions;
using Xunit;

namespace Domain.Tests;

/// <summary>
/// Tests for US14 - Public catalog integration.
///
/// AC05: Withdrawn and pending proposals are excluded immediately from tourist consultation.
/// AC06: Public experiences expose position (when ranking enabled), average score and rating count.
/// AC07: Original repository order is preserved when ranking is disabled.
/// </summary>
public class US14_PublicCatalogRankingTests
{
    private readonly InMemoryItineraryRepository _itineraryRepository = new();
    private readonly InMemoryExperienceProposalRepository _proposalRepository;
    private readonly InMemoryExperiencePackageRepository _packageRepository;
    private readonly InMemoryExperienceRatingRepository _ratingRepository;

    private readonly Itinerary _itinerary;
    private readonly Guid _segment1Id;
    private readonly Guid _segment2Id;

    private readonly PublicCatalogService _service;

    public US14_PublicCatalogRankingTests()
    {
        _proposalRepository = new InMemoryExperienceProposalRepository(_itineraryRepository);
        _packageRepository = new InMemoryExperiencePackageRepository(_itineraryRepository, _proposalRepository);
        _ratingRepository = new InMemoryExperienceRatingRepository();

        _itinerary = Itinerary.CreateDraft(
            "Test itinerary",
            "Culture",
            "Test description",
            "Italy",
            "editor-1").Value!;

        _itinerary.AddStop("First stop", "First stop description", 43.9100, 12.9130);
        _itinerary.AddStop("Second stop", "Second stop description", 43.9200, 12.9230);
        _itinerary.AddStop("Third stop", "Third stop description", 43.9300, 12.9330);

        var orderedSegments = _itinerary.GetOrderedSegments().ToList();
        _segment1Id = orderedSegments[0].Id;
        _segment2Id = orderedSegments[1].Id;

        _itinerary.Publish();
        _itineraryRepository.Items.Add(_itinerary);

        var rankingService = new ExperienceRankingService(
            _itineraryRepository,
            _proposalRepository,
            _ratingRepository);

        _service = new PublicCatalogService(
            _itineraryRepository,
            _proposalRepository,
            _packageRepository,
            _ratingRepository,
            rankingService);
    }

    [Fact]
    public async Task AC05_ShouldExcludeWithdrawnAndPendingProposals()
    {
        var approved = CreateApprovedProposal("Approved", _segment1Id, new DateTime(2026, 1, 1));
        var pending = CreateProposal("Pending", _segment1Id);
        var withdrawn = CreateApprovedProposal("Withdrawn", _segment1Id, new DateTime(2026, 1, 2));
        withdrawn.Withdraw().IsSuccess.Should().BeTrue();

        var result = await _service.GetPublishedItineraryByIdAsync(_itinerary.Id);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Experiences.Should().ContainSingle();
        result.Value.Experiences.Single().Id.Should().Be(approved.Id);
        result.Value.Experiences.Should().NotContain(e => e.Id == pending.Id);
        result.Value.Experiences.Should().NotContain(e => e.Id == withdrawn.Id);
    }

    [Fact]
    public async Task AC05_PriceChangeReturningToPending_ShouldImmediatelyLeaveRanking()
    {
        var top = CreateApprovedProposal("Top Experience", _segment1Id, new DateTime(2026, 1, 1), 20m);
        var second = CreateApprovedProposal("Second Experience", _segment1Id, new DateTime(2026, 1, 2), 20m);

        AddRatings(top, 5, 5);
        AddRatings(second, 3, 4);

        _itinerary.GetSegmentById(_segment1Id)!.SetRankingEnabled(true);

        var before = await _service.GetPublishedItineraryByIdAsync(_itinerary.Id);
        before.Value!.Experiences.Select(e => e.Id).Should().Equal(top.Id, second.Id);

        // Price change returns approved proposal to PendingApproval (US07 AC10).
        top.UpdatePrice(ExperiencePricingType.Paid, 30m).IsSuccess.Should().BeTrue();

        var after = await _service.GetPublishedItineraryByIdAsync(_itinerary.Id);
        after.Value!.Experiences.Should().ContainSingle();
        after.Value.Experiences[0].Id.Should().Be(second.Id);
        after.Value.Experiences[0].Position.Should().Be(1);
    }

    [Fact]
    public async Task AC06_WithRankingEnabled_ShouldReturnPositionAndRatingSummary()
    {
        var lowerScore = CreateApprovedProposal("Lower score", _segment1Id, new DateTime(2026, 1, 1));
        var higherScore = CreateApprovedProposal("Higher score", _segment1Id, new DateTime(2026, 1, 2));

        AddRatings(lowerScore, 3, 4);
        AddRatings(higherScore, 5, 5, 4);

        _itinerary.GetSegmentById(_segment1Id)!.SetRankingEnabled(true);

        var result = await _service.GetPublishedItineraryByIdAsync(_itinerary.Id);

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
    public async Task AC07_WithRankingDisabled_ShouldPreserveExactRepositoryOrderAcrossMultipleSegments()
    {
        var baseTime = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);
        var seg2First = CreateApprovedProposal("Seg2 First", _segment2Id, baseTime.AddHours(1), createdAtUtc: baseTime.AddMinutes(1));
        var seg1Middle = CreateApprovedProposal("Seg1 Middle", _segment1Id, baseTime.AddHours(2), createdAtUtc: baseTime.AddMinutes(2));
        var seg2Last = CreateApprovedProposal("Seg2 Last", _segment2Id, baseTime.AddHours(3), createdAtUtc: baseTime.AddMinutes(3));

        AddRatings(seg1Middle, 5, 5);
        AddRatings(seg2First, 3, 3, 3);

        var repositoryOrder = (await _proposalRepository.GetByItineraryAsync(_itinerary.Id))
            .Where(p => p.State.IsSelectableByTourist)
            .Select(p => p.Id)
            .ToList();

        repositoryOrder.Should().Equal(seg2First.Id, seg1Middle.Id, seg2Last.Id);

        var result = await _service.GetPublishedItineraryByIdAsync(_itinerary.Id);

        result.IsSuccess.Should().BeTrue();
        var experiences = result.Value!.Experiences;
        experiences.Select(e => e.Id).Should().Equal(repositoryOrder);
        experiences.Should().OnlyContain(e => e.Position == null);

        experiences.Single(e => e.Id == seg1Middle.Id).AverageScore.Should().Be(5m);
        experiences.Single(e => e.Id == seg1Middle.Id).RatingCount.Should().Be(2);
        experiences.Single(e => e.Id == seg2First.Id).AverageScore.Should().Be(3m);
        experiences.Single(e => e.Id == seg2First.Id).RatingCount.Should().Be(3);

        var unrated = experiences.Single(e => e.Id == seg2Last.Id);
        unrated.AverageScore.Should().BeNull();
        unrated.RatingCount.Should().Be(0);
    }

    [Fact]
    public async Task MixedSegments_ShouldOrderBySegmentAndRankOnlyEnabledSegment()
    {
        var baseTime = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);
        var seg1Low = CreateApprovedProposal("Seg1 Low", _segment1Id, baseTime, createdAtUtc: baseTime.AddMinutes(1));
        var seg1High = CreateApprovedProposal("Seg1 High", _segment1Id, baseTime.AddMinutes(5), createdAtUtc: baseTime.AddMinutes(2));
        var seg2A = CreateApprovedProposal("Seg2 A", _segment2Id, baseTime, createdAtUtc: baseTime.AddMinutes(3));
        var seg2B = CreateApprovedProposal("Seg2 B", _segment2Id, baseTime.AddMinutes(5), createdAtUtc: baseTime.AddMinutes(4));

        AddRatings(seg1Low, 2);
        AddRatings(seg1High, 5);
        AddRatings(seg2A, 1);
        AddRatings(seg2B, 5);

        _itinerary.GetSegmentById(_segment1Id)!.SetRankingEnabled(true);

        var result = await _service.GetPublishedItineraryByIdAsync(_itinerary.Id);

        result.IsSuccess.Should().BeTrue();
        var exps = result.Value!.Experiences;
        exps.Select(e => e.Id).Should().Equal(seg1High.Id, seg1Low.Id, seg2A.Id, seg2B.Id);
        exps[0].Position.Should().Be(1);
        exps[1].Position.Should().Be(2);
        exps[2].Position.Should().BeNull();
        exps[3].Position.Should().BeNull();
    }

    [Fact]
    public async Task PackageIncludedExperiences_ShouldExposeRealRatingSummaries()
    {
        var exp1 = CreateApprovedProposal("Exp 1", _segment1Id, new DateTime(2026, 1, 1), 20m);
        var exp2 = CreateApprovedProposal("Exp 2", _segment1Id, new DateTime(2026, 1, 2), 30m);

        AddRatings(exp1, 4, 5);
        AddRatings(exp2, 3);

        var package = ExperiencePackage.Create(
            _itinerary.Id, _segment1Id, "operator-1", "Combo", 40m, new[] { exp1, exp2 }).Value!;
        package.CurrentVersion.Approve("editor-1");
        _packageRepository.Items.Add(package);

        var result = await _service.GetPublishedItineraryByIdAsync(_itinerary.Id);

        result.IsSuccess.Should().BeTrue();
        var included = result.Value!.Packages.Single().IncludedExperiences;
        included.Single(e => e.Id == exp1.Id).AverageScore.Should().Be(4.5m);
        included.Single(e => e.Id == exp1.Id).RatingCount.Should().Be(2);
        included.Single(e => e.Id == exp2.Id).AverageScore.Should().Be(3m);
        included.Single(e => e.Id == exp2.Id).RatingCount.Should().Be(1);
    }

    [Fact]
    public async Task ThreeArgConstructor_WithApprovedProposal_ShouldNotThrow()
    {
        CreateApprovedProposal("Approved", _segment1Id, new DateTime(2026, 1, 1));
        var legacyService = new PublicCatalogService(
            _itineraryRepository, _proposalRepository, _packageRepository);

        var result = await legacyService.GetPublishedItineraryByIdAsync(_itinerary.Id);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Experiences.Should().ContainSingle();
        result.Value.Experiences[0].Position.Should().BeNull();
        result.Value.Experiences[0].AverageScore.Should().BeNull();
        result.Value.Experiences[0].RatingCount.Should().Be(0);
    }

    private ExperienceProposal CreateProposal(
        string title,
        Guid segmentId,
        decimal price = 0m,
        DateTime? createdAtUtc = null)
    {
        var pricingType = price > 0 ? ExperiencePricingType.Paid : ExperiencePricingType.Free;
        var result = ExperienceProposal.Create(
            _itinerary.Id,
            segmentId,
            "operator-1",
            title,
            $"{title} description",
            43.0,
            13.0,
            pricingType,
            price > 0 ? price : null,
            createdAtUtc: createdAtUtc);

        result.IsSuccess.Should().BeTrue();
        var proposal = result.Value!;
        _proposalRepository.Items.Add(proposal);
        return proposal;
    }

    private ExperienceProposal CreateApprovedProposal(
        string title,
        Guid segmentId,
        DateTime approvedAtUtc,
        decimal price = 0m,
        DateTime? createdAtUtc = null)
    {
        var proposal = CreateProposal(title, segmentId, price, createdAtUtc);
        proposal.Approve(approvedAtUtc).IsSuccess.Should().BeTrue();
        return proposal;
    }

    private void AddRatings(ExperienceProposal proposal, params int[] scores)
    {
        foreach (var score in scores)
        {
            var result = ExperienceRating.Create(
                proposal.Id, Guid.NewGuid(), score, null, DateTimeOffset.UtcNow);
            result.IsSuccess.Should().BeTrue();
            _ratingRepository.Items.Add(result.Value!);
        }
    }
}
