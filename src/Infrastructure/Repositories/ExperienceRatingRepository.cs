
using Application.DTOs.Responses;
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
            .OrderByDescending(rating => rating.CreatedAtUtc)
            .ThenBy(rating => rating.Id)
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Computes rating summaries (average score and count) for multiple proposals in a single SQL GROUP BY query.
    /// US13 AC06; US14 AC02, AC06.
    /// </summary>
    public async Task<IReadOnlyDictionary<Guid, ExperienceRatingSummaryResponse>> GetSummariesByProposalIdsAsync(
        IReadOnlyCollection<Guid> experienceProposalIds,
        CancellationToken cancellationToken = default)
    {
        if (experienceProposalIds.Count == 0)
            return new Dictionary<Guid, ExperienceRatingSummaryResponse>();

        var distinctIds = experienceProposalIds.Distinct().ToList();

        var grouped = await _context.ExperienceRatings
            .AsNoTracking()
            .Where(rating => distinctIds.Contains(rating.ExperienceProposalId))
            .GroupBy(rating => rating.ExperienceProposalId)
            .Select(group => new
            {
                ProposalId = group.Key,
                Count = group.Count(),
                Sum = group.Sum(rating => rating.Score)
            })
            .ToListAsync(cancellationToken);

        return grouped.ToDictionary(
            row => row.ProposalId,
            row => new ExperienceRatingSummaryResponse(
                row.ProposalId,
                Math.Round((decimal)row.Sum / row.Count, 1, MidpointRounding.AwayFromZero),
                row.Count));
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
