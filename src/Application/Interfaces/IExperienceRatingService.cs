using Application.DTOs.Requests;
using Application.DTOs.Responses;
using Domain.Common;

namespace Application.Interfaces;

/// <summary>
/// Service for managing anonymous tourist experience ratings.
/// US13 AC01, AC02, AC04, AC05, AC06, AC07, AC08.
/// </summary>
public interface IExperienceRatingService
{
    /// <summary>
    /// Creates or updates an anonymous rating for an approved experience.
    /// US13 AC01, AC02, AC04, AC08.
    /// </summary>
    Task<Result<ExperienceRatingResponse>> CreateOrUpdateRatingAsync(
        Guid itineraryId,
        Guid experienceProposalId,
        Guid sessionId,
        CreateExperienceRatingRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves all ratings for an experience belonging to an itinerary.
    /// Hidden comments are masked in the returned responses.
    /// US13 AC01, AC07.
    /// </summary>
    Task<Result<IReadOnlyList<ExperienceRatingResponse>>> GetRatingsAsync(
        Guid itineraryId,
        Guid experienceProposalId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes an existing rating belonging to the specified anonymous session.
    /// US13 AC05.
    /// </summary>
    Task<Result<bool>> DeleteRatingAsync(
        Guid itineraryId,
        Guid experienceProposalId,
        Guid sessionId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves the rating summary for an experience belonging to an itinerary.
    /// US13 AC06.
    /// </summary>
    Task<Result<ExperienceRatingSummaryResponse>> GetRatingSummaryAsync(
        Guid itineraryId,
        Guid experienceProposalId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// US13 AC07:
    /// Hides an inappropriate comment after verifying that
    /// the editor is responsible for the itinerary and that the
    /// experience proposal belongs to that itinerary.
    /// The rating score remains unchanged.
    /// </summary>
    Task<Result<ExperienceRatingResponse>> HideCommentAsync(
        Guid itineraryId,
        Guid experienceProposalId,
        Guid ratingId,
        string authenticatedEditorId,
        string reason,
        CancellationToken cancellationToken = default);
}
