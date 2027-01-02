using Application.DTOs.Responses;
using Domain.Common;
using Domain.Entities;

namespace Application.Interfaces;

/// <summary>
/// Service for calculating the ranking of approved experiences within an itinerary segment.
/// US14 AC02, AC03, AC04.
/// </summary>
public interface IExperienceRankingService
{
    /// <summary>
    /// Returns the ranking of approved experiences belonging to a segment.
    /// The ranking is calculated using the average score, rating count,
    /// approval date and alphabetical title.
    /// Experiences without ratings are placed at the bottom.
    /// </summary>
    Task<Result<IReadOnlyList<ExperienceRankingItemResponse>>> GetSegmentRankingAsync(
        Guid itineraryId,
        Guid segmentId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Orders already-loaded approved proposals using pre-aggregated rating summaries.
    /// </summary>
    IReadOnlyList<ExperienceRankingItemResponse> RankProposals(
        IReadOnlyList<ExperienceProposal> approvedProposals,
        IReadOnlyDictionary<Guid, ExperienceRatingSummaryResponse> summaries);
}
