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
    private readonly IExperienceProposalRepository _proposalRepository;
    private readonly IExperienceRatingRepository _ratingRepository;
    private readonly IItineraryRepository _itineraryRepository;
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

    public async Task<Result<ExperienceRatingResponse>> CreateOrUpdateRatingAsync(
        Guid itineraryId,
        Guid experienceProposalId,
        Guid sessionId,
        CreateExperienceRatingRequest request,
        CancellationToken cancellationToken = default)
    {
        if (sessionId == Guid.Empty)
            return Result<ExperienceRatingResponse>.Failure(
                "Anonymous session identifier is required.");

        if (request == null)
            return Result<ExperienceRatingResponse>.Failure(
                "Rating payload is required.");

        if (!request.Score.HasValue)
            return Result<ExperienceRatingResponse>.Failure(
                "Score is required.");

        var proposal = await _proposalRepository.GetByIdAsync(
            itineraryId,
            experienceProposalId,
            cancellationToken);

        if (proposal == null)
            return Result<ExperienceRatingResponse>.NotFound(
                "Experience proposal not found.");

        if (proposal.Status != ProposalStatus.Approved)
            return Result<ExperienceRatingResponse>.Failure(
                ErrorType.Validation,
                "Only approved experiences can be rated.");

        var existingRating = await _ratingRepository.GetBySessionAsync(
            experienceProposalId,
            sessionId,
            cancellationToken);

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

    public async Task<Result<IReadOnlyList<ExperienceRatingResponse>>> GetRatingsAsync(
        Guid itineraryId,
        Guid experienceProposalId,
        CancellationToken cancellationToken = default)
    {
        var proposal = await _proposalRepository.GetByIdAsync(
            itineraryId,
            experienceProposalId,
            cancellationToken);

        if (proposal == null)
            return Result<IReadOnlyList<ExperienceRatingResponse>>.NotFound(
                "Experience proposal not found.");

        var ratings = await _ratingRepository.GetByExperienceProposalAsync(
            experienceProposalId,
            cancellationToken);

        var responses = ratings
            .Select(ExperienceRatingResponse.FromEntity)
            .ToList();

        return Result<IReadOnlyList<ExperienceRatingResponse>>.Success(responses);
    }

    public async Task<Result<bool>> DeleteRatingAsync(
        Guid itineraryId,
        Guid experienceProposalId,
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        if (sessionId == Guid.Empty)
            return Result<bool>.Failure(
                "Anonymous session identifier is required.");

        var proposal = await _proposalRepository.GetByIdAsync(
            itineraryId,
            experienceProposalId,
            cancellationToken);

        if (proposal == null)
            return Result<bool>.NotFound(
                "Experience proposal not found.");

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

    public async Task<Result<ExperienceRatingSummaryResponse>> GetRatingSummaryAsync(
        Guid itineraryId,
        Guid experienceProposalId,
        CancellationToken cancellationToken = default)
    {
        var proposal = await _proposalRepository.GetByIdAsync(
            itineraryId,
            experienceProposalId,
            cancellationToken);

        if (proposal == null)
            return Result<ExperienceRatingSummaryResponse>.NotFound(
                "Experience proposal not found.");

        var summaries = await _ratingRepository.GetSummariesByProposalIdsAsync(
            new[] { experienceProposalId },
            cancellationToken);

        if (summaries.TryGetValue(experienceProposalId, out var summary))
            return Result<ExperienceRatingSummaryResponse>.Success(summary);

        return Result<ExperienceRatingSummaryResponse>.Success(
            new ExperienceRatingSummaryResponse(experienceProposalId, null, 0));
    }

    public async Task<Result<ExperienceRatingResponse>> HideCommentAsync(
        Guid itineraryId,
        Guid experienceProposalId,
        Guid ratingId,
        string authenticatedEditorId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(authenticatedEditorId))
        {
            return Result<ExperienceRatingResponse>.Forbidden(
                "You are not authorized to moderate ratings for this itinerary.");
        }

        var itinerary = await _itineraryRepository.GetByIdWithSegmentsAsync(
            itineraryId,
            cancellationToken);

        if (itinerary == null)
            return Result<ExperienceRatingResponse>.NotFound(
                "Itinerary not found.");

        if (!itinerary.IsResponsibleEditor(authenticatedEditorId))
        {
            return Result<ExperienceRatingResponse>.Forbidden(
                "You are not authorized to moderate ratings for this itinerary.");
        }

        // Prevent cross-itinerary IDOR: ensure the experience belongs to this itinerary.
        var proposal = await _proposalRepository.GetByIdAsync(
            itineraryId,
            experienceProposalId,
            cancellationToken);

        if (proposal == null)
            return Result<ExperienceRatingResponse>.NotFound(
                "Experience proposal not found for this itinerary.");

        var rating = await _ratingRepository.GetByIdAsync(
            experienceProposalId,
            ratingId,
            cancellationToken);

        if (rating == null)
            return Result<ExperienceRatingResponse>.NotFound(
                "Rating not found for this experience.");

        var hideResult = rating.HideComment(
            reason,
            _clock.GetUtcNow());

        if (hideResult.IsFailure)
            return Result<ExperienceRatingResponse>.Failure(
                hideResult.ErrorType,
                hideResult.Errors);

        await _ratingRepository.SaveChangesAsync(cancellationToken);

        return Result<ExperienceRatingResponse>.Success(
            ExperienceRatingResponse.FromEntity(hideResult.Value!));
    }
}
