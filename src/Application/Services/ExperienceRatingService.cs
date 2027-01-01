
using Application.DTOs.Requests;
using Application.DTOs.Responses;
using Application.Interfaces;
using Domain.Common;
using Domain.Entities;
using Domain.States;

namespace Application.Services;

/// <summary>
/// Service for managing anonymous tourist experience ratings.
///
/// US13 AC01, AC02, AC03, AC04, AC05, AC06, AC07, AC08.
///
/// AC08: Ratings are anonymous and are not verified against an actual visit
/// or the uniqueness of the tourist, since the first version does not
/// provide booking functionality or tourist accounts.
/// </summary>
public class ExperienceRatingService : IExperienceRatingService
{
    // Repository used to retrieve the experience proposal
    // and verify that it is approved before accepting a rating.
    private readonly IExperienceProposalRepository _proposalRepository;

    // Repository used to retrieve, create, update and delete tourist ratings.
    private readonly IExperienceRatingRepository _ratingRepository;

    // Repository used to retrieve itineraries and verify editor permissions.
    private readonly IItineraryRepository _itineraryRepository;

    // Time provider used to obtain the current UTC timestamp.
    private readonly TimeProvider _clock;

    public ExperienceRatingService(
        IExperienceProposalRepository proposalRepository,
        IExperienceRatingRepository ratingRepository,
        IItineraryRepository itineraryRepository,
        TimeProvider? clock = null)
    {
        _proposalRepository = proposalRepository;
        _ratingRepository = ratingRepository;
        _itineraryRepository = itineraryRepository;
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>
    /// US13 AC01, AC02, AC03, AC04, AC08:
    /// Creates a new anonymous tourist rating or updates an existing one.
    ///
    /// Only approved experiences can be rated.
    /// If a rating already exists for the same experience and anonymous
    /// session, the existing rating is updated instead of creating
    /// a duplicate rating.
    ///
    /// AC08: No verification of an actual visit or of the tourist's
    /// unique identity is performed. The session identifier is used only
    /// to associate ratings with an anonymous session and prevent duplicate
    /// ratings within that same session.
    /// </summary>
    public async Task<Result<ExperienceRatingResponse>> CreateOrUpdateRatingAsync(
        Guid itineraryId,
        Guid experienceProposalId,
        Guid sessionId,
        CreateExperienceRatingRequest request,
        CancellationToken cancellationToken = default)
    {
        // AC01, AC02: The rating request payload is mandatory.
        if (request == null)
            return Result<ExperienceRatingResponse>.Failure(
                "Rating payload is required.");

        // AC02: A score is mandatory.
        if (!request.Score.HasValue)
            return Result<ExperienceRatingResponse>.Failure(
                "Score is required.");

        // AC02: Retrieve the experience proposal using its itinerary
        // and proposal identifiers.
        var proposal = await _proposalRepository.GetByIdAsync(
            itineraryId,
            experienceProposalId,
            cancellationToken);

        // Return NotFound if the requested experience proposal does not exist.
        if (proposal == null)
            return Result<ExperienceRatingResponse>.NotFound(
                "Experience proposal not found.");

        // AC02: Only approved experiences can receive tourist ratings.
        if (proposal.Status != ProposalStatus.Approved)
            return Result<ExperienceRatingResponse>.Failure(
                ErrorType.Validation,
                "Only approved experiences can be rated.");

        // AC01, AC02, AC03, AC04:
        // Search for an existing rating associated with the same
        // experience proposal and anonymous session.
        //
        // AC08: The session identifier is used only for anonymous rating
        // management. It does not verify the tourist's identity or confirm
        // an actual visit. Different sessions may belong to the same person.
        var existingRating = await _ratingRepository.GetBySessionAsync(
            experienceProposalId,
            sessionId,
            cancellationToken);

        // AC04: Update the existing rating instead of creating a duplicate.
        if (existingRating != null)
        {
            var updateResult = existingRating.Update(
                request.Score.Value,
                request.Comment,
                _clock.GetUtcNow());

            if (updateResult.IsFailure)
                return Result<ExperienceRatingResponse>.Failure(
                    updateResult.ErrorType,
                    updateResult.Errors);

            await _ratingRepository.SaveChangesAsync(cancellationToken);

            return Result<ExperienceRatingResponse>.Success(
                ExperienceRatingResponse.FromEntity(updateResult.Value!));
        }

        // AC01, AC02, AC03: Create a new anonymous rating.
        // AC08: No booking or tourist account verification is required.
        var ratingResult = ExperienceRating.Create(
            experienceProposalId,
            sessionId,
            request.Score.Value,
            request.Comment,
            _clock.GetUtcNow());

        if (ratingResult.IsFailure)
            return Result<ExperienceRatingResponse>.Failure(
                ratingResult.ErrorType,
                ratingResult.Errors);

        await _ratingRepository.AddAsync(
            ratingResult.Value!,
            cancellationToken);

        await _ratingRepository.SaveChangesAsync(cancellationToken);

        return Result<ExperienceRatingResponse>.Success(
            ExperienceRatingResponse.FromEntity(ratingResult.Value!));
    }

    /// <summary>
    /// US13 AC05:
    /// Deletes an existing rating belonging to the specified anonymous session.
    ///
    /// A tourist can delete only the rating associated with their own
    /// session identifier.
    /// </summary>
    public async Task<Result<bool>> DeleteRatingAsync(
        Guid experienceProposalId,
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        // AC05: Search for the rating using both the experience identifier
        // and the anonymous session identifier.
        var existingRating = await _ratingRepository.GetBySessionAsync(
            experienceProposalId,
            sessionId,
            cancellationToken);

        if (existingRating == null)
            return Result<bool>.NotFound(
                "Rating not found for this anonymous session.");

        await _ratingRepository.DeleteAsync(
            existingRating,
            cancellationToken);

        await _ratingRepository.SaveChangesAsync(cancellationToken);

        return Result<bool>.Success(true);
    }

    /// <summary>
    /// US13 AC06:
    /// Retrieves the rating summary for an experience.
    ///
    /// The summary contains the average score rounded to one decimal
    /// place and the total number of ratings.
    ///
    /// Hidden comments remain included in the calculation.
    /// </summary>
    public async Task<Result<ExperienceRatingSummaryResponse>> GetRatingSummaryAsync(
        Guid experienceProposalId,
        CancellationToken cancellationToken = default)
    {
        // AC06: Retrieve all ratings associated with the experience proposal.
        var ratings = await _ratingRepository.GetByExperienceProposalAsync(
            experienceProposalId,
            cancellationToken);

        var ratingCount = ratings.Count;

        if (ratingCount == 0)
        {
            var emptySummary = new ExperienceRatingSummaryResponse(
                experienceProposalId,
                null,
                0);

            return Result<ExperienceRatingSummaryResponse>.Success(
                emptySummary);
        }

        // AC06: Calculate the average using all ratings,
        // including ratings whose comments have been hidden.
        var averageScore = Math.Round(
            ratings.Average(rating => (decimal)rating.Score),
            1,
            MidpointRounding.AwayFromZero);

        var summary = new ExperienceRatingSummaryResponse(
            experienceProposalId,
            averageScore,
            ratingCount);

        return Result<ExperienceRatingSummaryResponse>.Success(summary);
    }

    /// <summary>
    /// US13 AC07:
    /// Allows the responsible editor of an itinerary to hide an inappropriate
    /// tourist comment by providing a moderation reason.
    ///
    /// Hiding a comment does not delete the rating or affect its score.
    /// </summary>
    public async Task<Result<ExperienceRatingResponse>> HideCommentAsync(
        Guid itineraryId,
        Guid experienceProposalId,
        Guid ratingId,
        string authenticatedEditorId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        // AC07: Retrieve the itinerary to verify the editor's permissions.
        var itinerary = await _itineraryRepository.GetByIdWithSegmentsAsync(
            itineraryId,
            cancellationToken);

        if (itinerary == null)
            return Result<ExperienceRatingResponse>.NotFound(
                "Itinerary not found.");

        // AC07: Only the responsible editor can moderate comments
        // belonging to experiences in this itinerary.
        if (!itinerary.IsResponsibleEditor(authenticatedEditorId))
        {
            return Result<ExperienceRatingResponse>.Forbidden(
                "You are not authorized to moderate ratings for this itinerary.");
        }

        // AC07: Retrieve the rating belonging to the specified experience.
        var rating = await _ratingRepository.GetByIdAsync(
            experienceProposalId,
            ratingId,
            cancellationToken);

        if (rating == null)
            return Result<ExperienceRatingResponse>.NotFound(
                "Rating not found for this experience.");

        // AC07: Hide the comment and record the moderation reason and timestamp.
        var hideResult = rating.HideComment(
            reason,
            _clock.GetUtcNow());

        if (hideResult.IsFailure)
            return Result<ExperienceRatingResponse>.Failure(
                hideResult.ErrorType,
                hideResult.Errors);

        // Persist the moderation changes.
        await _ratingRepository.SaveChangesAsync(cancellationToken);

        // Return the moderated rating.
        return Result<ExperienceRatingResponse>.Success(
            ExperienceRatingResponse.FromEntity(hideResult.Value!));
    }
}
