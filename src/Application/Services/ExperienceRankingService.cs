using Application.DTOs.Responses;
using Application.Interfaces;
using Domain.Common;
using Domain.Entities;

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

        var summaries = await _ratingRepository.GetSummariesByProposalIdsAsync(
            approvedProposals.Select(p => p.Id).ToList(),
            cancellationToken);

        return Result<IReadOnlyList<ExperienceRankingItemResponse>>.Success(
            RankProposalsCore(approvedProposals, summaries));
    }

    public IReadOnlyList<ExperienceRankingItemResponse> RankProposals(
        IReadOnlyList<ExperienceProposal> approvedProposals,
        IReadOnlyDictionary<Guid, ExperienceRatingSummaryResponse> summaries) =>
        RankProposalsCore(approvedProposals, summaries);

    internal static IReadOnlyList<ExperienceRankingItemResponse> RankProposalsCore(
        IReadOnlyList<ExperienceProposal> approvedProposals,
        IReadOnlyDictionary<Guid, ExperienceRatingSummaryResponse> summaries)
    {
        if (approvedProposals.Count == 0)
            return Array.Empty<ExperienceRankingItemResponse>();

        var proposalsById = approvedProposals.ToDictionary(proposal => proposal.Id);

        var rankingItems = approvedProposals
            .Select(proposal =>
            {
                summaries.TryGetValue(proposal.Id, out var summary);
                return new ExperienceRankingItemResponse(
                    Position: 0,
                    ExperienceProposalId: proposal.Id,
                    Title: proposal.Title,
                    AverageScore: summary?.AverageScore,
                    RatingCount: summary?.RatingCount ?? 0);
            })
            .ToList();

        return rankingItems
            .OrderBy(item => !item.AverageScore.HasValue)
            .ThenByDescending(item => item.AverageScore)
            .ThenByDescending(item => item.RatingCount)
            .ThenBy(item => proposalsById[item.ExperienceProposalId].ApprovedAtUtc ?? DateTime.MaxValue)
            .ThenBy(item => item.Title, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.ExperienceProposalId)
            .Select((item, index) => item with { Position = index + 1 })
            .ToList();
    }
}
