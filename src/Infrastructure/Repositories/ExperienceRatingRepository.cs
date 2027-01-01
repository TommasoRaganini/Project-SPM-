
using Application.Interfaces;
using Domain.Entities;
using Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Repositories;

/// <summary>
/// Repository for managing anonymous tourist experience ratings.
/// US13 AC04, AC05, AC06, AC07.
/// </summary>
public class ExperienceRatingRepository : IExperienceRatingRepository
{
    private readonly ApplicationDbContext _context;

    public ExperienceRatingRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    /// <summary>
    /// Adds a new experience rating.
    /// </summary>
    public async Task AddAsync(
        ExperienceRating rating,
        CancellationToken cancellationToken = default)
    {
        await _context.ExperienceRatings.AddAsync(
            rating,
            cancellationToken);
    }

    /// <summary>
    /// Gets a rating by experience proposal and anonymous session.
    /// </summary>
    public async Task<ExperienceRating?> GetBySessionAsync(
        Guid experienceProposalId,
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        return await _context.ExperienceRatings
            .FirstOrDefaultAsync(
                rating =>
                    rating.ExperienceProposalId == experienceProposalId &&
                    rating.SessionId == sessionId,
                cancellationToken);
    }

    /// <summary>
    /// US13 AC07: Gets a specific rating for moderation.
    /// </summary>
    public async Task<ExperienceRating?> GetByIdAsync(
        Guid experienceProposalId,
        Guid ratingId,
        CancellationToken cancellationToken = default)
    {
        return await _context.ExperienceRatings
            .FirstOrDefaultAsync(
                rating =>
                    rating.ExperienceProposalId == experienceProposalId &&
                    rating.Id == ratingId,
                cancellationToken);
    }

    /// <summary>
    /// Gets all ratings associated with an experience proposal.
    /// </summary>
    public async Task<IReadOnlyList<ExperienceRating>> GetByExperienceProposalAsync(
        Guid experienceProposalId,
        CancellationToken cancellationToken = default)
    {
        return await _context.ExperienceRatings
            .Where(rating => rating.ExperienceProposalId == experienceProposalId)
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Deletes an existing experience rating.
    /// </summary>
    public Task DeleteAsync(
        ExperienceRating rating,
        CancellationToken cancellationToken = default)
    {
        _context.ExperienceRatings.Remove(rating);

        return Task.CompletedTask;
    }

    /// <summary>
    /// Persists pending changes.
    /// </summary>
    public async Task SaveChangesAsync(
        CancellationToken cancellationToken = default)
    {
        await _context.SaveChangesAsync(cancellationToken);
    }
}
