
using Application.DTOs.Responses;
using Domain.Entities;

namespace Application.Interfaces;

/// <summary>
/// Repository for managing anonymous experience ratings.
/// US13 AC04, AC05, AC06.
/// </summary>
public interface IExperienceRatingRepository
{
    /// <summary>
    /// Adds a new experience rating.
    /// </summary>
    Task AddAsync(
        ExperienceRating rating,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a rating by experience proposal and anonymous session.
    /// </summary>
    Task<ExperienceRating?> GetBySessionAsync(
        Guid experienceProposalId,
        Guid sessionId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets all ratings associated with an experience proposal.
    /// </summary>
    Task<IReadOnlyList<ExperienceRating>> GetByExperienceProposalAsync(
        Guid experienceProposalId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes an existing experience rating.
    /// </summary>
    Task DeleteAsync(
        ExperienceRating rating,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Persists pending changes.
    /// </summary>
    Task SaveChangesAsync(
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a rating by experience proposal and rating identifiers.
    /// US13 AC07.
    /// </summary>
    Task<ExperienceRating?> GetByIdAsync(
        Guid experienceProposalId,
        Guid ratingId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Computes rating summaries (average score and count) for multiple proposals in a single query.
    /// US13 AC06; US14 AC02, AC06.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, ExperienceRatingSummaryResponse>> GetSummariesByProposalIdsAsync(
        IReadOnlyCollection<Guid> experienceProposalIds,
        CancellationToken cancellationToken = default);
}
