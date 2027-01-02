
using Application.Services;
using Domain.Entities;
using Xunit;

namespace Domain.Tests;

/// <summary>
/// Tests for US14 - Experience ranking based on tourists' ratings.
///
/// AC02: Approved experiences are ordered by decreasing average score.
/// AC03: Ties are resolved by rating count, approval date and alphabetical title.
/// AC04: Experiences without ratings are placed at the bottom,
///       ordered by approval date and without an average score.
/// </summary>
public class US14_ExperienceRankingServiceTests
{
    // US14 AC02 - Ranking by average score and approved proposals only.

    [Fact]
    public async Task GetSegmentRanking_ShouldOrderByAverageScoreDescending()
    {
        var context = CreateTestContext();

        var lower = CreateApprovedProposal(
            context, "Lower score", new DateTime(2026, 1, 1));

        var higher = CreateApprovedProposal(
            context, "Higher score", new DateTime(2026, 1, 2));

        AddRatings(context, lower, 3, 4);
        AddRatings(context, higher, 5, 5);

        var result = await context.Service.GetSegmentRankingAsync(
            context.ItineraryId, context.SegmentId);

        Assert.True(result.IsSuccess);
        Assert.Equal(higher.Id, result.Value![0].ExperienceProposalId);
        Assert.Equal(lower.Id, result.Value[1].ExperienceProposalId);
        Assert.Equal(5m, result.Value[0].AverageScore);
        Assert.Equal(3.5m, result.Value[1].AverageScore);
    }

    [Fact]
    public async Task GetSegmentRanking_ShouldExcludeNonApprovedProposals()
    {
        var context = CreateTestContext();

        var approved = CreateApprovedProposal(
            context, "Approved", new DateTime(2026, 1, 1));

        var pendingResult = ExperienceProposal.Create(
            context.ItineraryId,
            context.SegmentId,
            "operator-1",
            "Pending",
            "Pending proposal description",
            43.0,
            13.0);

        Assert.True(pendingResult.IsSuccess);

        context.Proposals.Items.Add(pendingResult.Value!);

        var result = await context.Service.GetSegmentRankingAsync(
            context.ItineraryId, context.SegmentId);

        Assert.True(result.IsSuccess);

        var item = Assert.Single(result.Value!);

        Assert.Equal(approved.Id, item.ExperienceProposalId);
    }

    // US14 AC03 - Tie-breaking rules.

    [Fact]
    public async Task GetSegmentRanking_ShouldUseRatingCountWhenAverageIsEqual()
    {
        var context = CreateTestContext();

        var fewerRatings = CreateApprovedProposal(
            context, "Fewer ratings", new DateTime(2026, 1, 1));

        var moreRatings = CreateApprovedProposal(
            context, "More ratings", new DateTime(2026, 1, 2));

        AddRatings(context, fewerRatings, 4, 4);
        AddRatings(context, moreRatings, 4, 4, 4);

        var result = await context.Service.GetSegmentRankingAsync(
            context.ItineraryId, context.SegmentId);

        Assert.True(result.IsSuccess);
        Assert.Equal(moreRatings.Id, result.Value![0].ExperienceProposalId);
        Assert.Equal(fewerRatings.Id, result.Value[1].ExperienceProposalId);
    }

    [Fact]
    public async Task GetSegmentRanking_ShouldUseEarlierApprovalDateWhenScoreAndCountAreEqual()
    {
        var context = CreateTestContext();

        var earlier = CreateApprovedProposal(
            context, "Earlier", new DateTime(2026, 1, 1));

        var later = CreateApprovedProposal(
            context, "Later", new DateTime(2026, 1, 2));

        AddRatings(context, earlier, 4, 5);
        AddRatings(context, later, 4, 5);

        var result = await context.Service.GetSegmentRankingAsync(
            context.ItineraryId, context.SegmentId);

        Assert.True(result.IsSuccess);
        Assert.Equal(earlier.Id, result.Value![0].ExperienceProposalId);
        Assert.Equal(later.Id, result.Value[1].ExperienceProposalId);
    }

    [Fact]
    public async Task GetSegmentRanking_ShouldUseAlphabeticalTitleAsFinalTieBreaker()
    {
        var context = CreateTestContext();

        var beta = CreateApprovedProposal(
            context, "Beta", new DateTime(2026, 1, 1));

        var alpha = CreateApprovedProposal(
            context, "Alpha", new DateTime(2026, 1, 1));

        AddRatings(context, beta, 4, 5);
        AddRatings(context, alpha, 4, 5);

        var result = await context.Service.GetSegmentRankingAsync(
            context.ItineraryId, context.SegmentId);

        Assert.True(result.IsSuccess);
        Assert.Equal(alpha.Id, result.Value![0].ExperienceProposalId);
        Assert.Equal(beta.Id, result.Value[1].ExperienceProposalId);
    }

    // US14 AC04 - Experiences without ratings.

    [Fact]
    public async Task GetSegmentRanking_ShouldPlaceUnratedProposalsAtTheBottom()
    {
        var context = CreateTestContext();

        var rated = CreateApprovedProposal(
            context, "Rated", new DateTime(2026, 1, 1));

        var unrated = CreateApprovedProposal(
            context, "Unrated", new DateTime(2026, 1, 2));

        AddRatings(context, rated, 3, 4);

        var result = await context.Service.GetSegmentRankingAsync(
            context.ItineraryId, context.SegmentId);

        Assert.True(result.IsSuccess);
        Assert.Equal(rated.Id, result.Value![0].ExperienceProposalId);
        Assert.Equal(unrated.Id, result.Value[1].ExperienceProposalId);
    }

    [Fact]
    public async Task GetSegmentRanking_ShouldOrderUnratedProposalsByApprovalDate()
    {
        var context = CreateTestContext();

        var later = CreateApprovedProposal(
            context, "Later", new DateTime(2026, 1, 2));

        var earlier = CreateApprovedProposal(
            context, "Earlier", new DateTime(2026, 1, 1));

        var result = await context.Service.GetSegmentRankingAsync(
            context.ItineraryId, context.SegmentId);

        Assert.True(result.IsSuccess);
        Assert.Equal(earlier.Id, result.Value![0].ExperienceProposalId);
        Assert.Equal(later.Id, result.Value[1].ExperienceProposalId);
    }

    [Fact]
    public async Task GetSegmentRanking_ShouldReturnNullAverageAndZeroCountForUnratedProposal()
    {
        var context = CreateTestContext();

        var unrated = CreateApprovedProposal(
            context, "Unrated", new DateTime(2026, 1, 1));

        var result = await context.Service.GetSegmentRankingAsync(
            context.ItineraryId, context.SegmentId);

        Assert.True(result.IsSuccess);

        var item = Assert.Single(result.Value!);

        Assert.Equal(unrated.Id, item.ExperienceProposalId);
        Assert.Null(item.AverageScore);
        Assert.Equal(0, item.RatingCount);
        Assert.Equal(1, item.Position);
    }

    private static TestContext CreateTestContext()
    {
        var itineraryRepository = new InMemoryItineraryRepository();

        var itineraryResult = Itinerary.CreateDraft(
            "Test itinerary",
            "Cultura",
            "Test itinerary description",
            "Pesaro",
            "editor-1");

        Assert.True(itineraryResult.IsSuccess);

        var itinerary = itineraryResult.Value!;

        var firstStop = itinerary.AddStop(
            "Prima tappa",
            "Descrizione prima tappa",
            43.9100,
            12.9130);

        var secondStop = itinerary.AddStop(
            "Seconda tappa",
            "Descrizione seconda tappa",
            43.9200,
            12.9230);

        Assert.True(firstStop.IsSuccess);
        Assert.True(secondStop.IsSuccess);

        var segment = Assert.Single(itinerary.GetOrderedSegments());

        segment.SetRankingEnabled(true);

        itineraryRepository.Items.Add(itinerary);

        var proposalRepository =
            new InMemoryExperienceProposalRepository(itineraryRepository);

        var ratingRepository = new InMemoryExperienceRatingRepository();

        var service = new ExperienceRankingService(
            itineraryRepository,
            proposalRepository,
            ratingRepository);

        return new TestContext(
            service,
            proposalRepository,
            ratingRepository,
            itinerary.Id,
            segment.Id);
    }

    private static ExperienceProposal CreateApprovedProposal(
        TestContext context,
        string title,
        DateTime approvedAtUtc)
    {
        var proposalResult = ExperienceProposal.Create(
            context.ItineraryId,
            context.SegmentId,
            "operator-1",
            title,
            $"{title} description",
            43.0,
            13.0);

        Assert.True(proposalResult.IsSuccess);

        var proposal = proposalResult.Value!;

        var approvalResult = proposal.Approve(approvedAtUtc);

        Assert.True(approvalResult.IsSuccess);

        context.Proposals.Items.Add(proposal);

        return proposal;
    }

    private static void AddRatings(
        TestContext context,
        ExperienceProposal proposal,
        params int[] scores)
    {
        foreach (var score in scores)
        {
            var ratingResult = ExperienceRating.Create(
                proposal.Id,
                Guid.NewGuid(),
                score,
                null,
                DateTimeOffset.UtcNow);

            Assert.True(ratingResult.IsSuccess);

            context.Ratings.Items.Add(ratingResult.Value!);
        }
    }

    private sealed record TestContext(
        ExperienceRankingService Service,
        InMemoryExperienceProposalRepository Proposals,
        InMemoryExperienceRatingRepository Ratings,
        Guid ItineraryId,
        Guid SegmentId);
}
