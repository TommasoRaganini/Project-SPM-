
using Application.DTOs.Responses;
using Application.Interfaces;
using Domain.Common;

namespace Application.Services;

/// <summary>
/// Calculates the ranking of approved experiences within an itinerary segment.
/// US14 AC02, AC03, AC04.
/// </summary>
public class ExperienceRankingService : IExperienceRankingService
{
    private readonly IItineraryRepository _itineraryRepository;
    private readonly IExperienceProposalRepository _proposalRepository;
    private readonly IExperienceRatingRepository _ratingRepository;

    public ExperienceRankingService(
        IItineraryRepository itineraryRepository,
        IExperienceProposalRepository proposalRepository,
        IExperienceRatingRepository ratingRepository)
    {
        _itineraryRepository = itineraryRepository;
        _proposalRepository = proposalRepository;
        _ratingRepository = ratingRepository;
    }

    /// <summary>
    /// Calculates the ranking of approved experiences belonging to a segment.
    /// US14 AC02: higher average scores come first.
    /// US14 AC03: ties are resolved by rating count, approval date and title.
    /// US14 AC04: experiences without ratings are placed at the bottom.
    /// </summary>
    public async Task<Result<IReadOnlyList<ExperienceRankingItemResponse>>> GetSegmentRankingAsync(
        Guid itineraryId,
        Guid segmentId,
        CancellationToken cancellationToken = default)
    {
        if (itineraryId == Guid.Empty)
        {
            return Result<IReadOnlyList<ExperienceRankingItemResponse>>.Failure(
                "Itinerary identifier is required.");
        }

        if (segmentId == Guid.Empty)
        {
            return Result<IReadOnlyList<ExperienceRankingItemResponse>>.Failure(
                "Segment identifier is required.");
        }

        var itinerary = await _itineraryRepository.GetByIdWithSegmentsAsync(
            itineraryId,
            cancellationToken);

        if (itinerary == null)
        {
            return Result<IReadOnlyList<ExperienceRankingItemResponse>>.NotFound(
                "Itinerary not found.");
        }

        var segment = itinerary.GetSegmentById(segmentId);

        if (segment == null)
        {
            return Result<IReadOnlyList<ExperienceRankingItemResponse>>.NotFound(
                "Segment not found.");
        }

        if (!segment.IsRankingEnabled)
        {
            return Result<IReadOnlyList<ExperienceRankingItemResponse>>.Failure(
                "Ranking is not enabled for this segment.");
        }

        var proposals = await _proposalRepository.GetByItineraryAsync(
            itineraryId,
            cancellationToken);

        var approvedProposals = proposals
            .Where(proposal =>
                proposal.SegmentId == segmentId &&
                proposal.State.IsSelectableByTourist)
            .ToList();

        var rankingItems = new List<ExperienceRankingItemResponse>();

        foreach (var proposal in approvedProposals)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var ratings = await _ratingRepository.GetByExperienceProposalAsync(
                proposal.Id,
                cancellationToken);

            decimal? averageScore = ratings.Count == 0
                ? null
                : Math.Round(
                    (decimal)ratings.Average(rating => rating.Score),
                    1,
                    MidpointRounding.AwayFromZero);

            rankingItems.Add(new ExperienceRankingItemResponse(
                Position: 0,
                ExperienceProposalId: proposal.Id,
                Title: proposal.Title,
                AverageScore: averageScore,
                RatingCount: ratings.Count));
        }

        var orderedItems = rankingItems
            .OrderBy(item => !item.AverageScore.HasValue)
            .ThenByDescending(item => item.AverageScore)
            .ThenByDescending(item => item.RatingCount)
            .ThenBy(item =>
                approvedProposals
                    .First(proposal => proposal.Id == item.ExperienceProposalId)
                    .ApprovedAtUtc ?? DateTime.MaxValue)
            .ThenBy(item => item.Title, StringComparer.OrdinalIgnoreCase)
            .Select((item, index) => item with { Position = index + 1 })
            .ToList();

        return Result<IReadOnlyList<ExperienceRankingItemResponse>>.Success(
            orderedItems);
    }
}
