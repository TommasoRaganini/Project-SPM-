using Application.DTOs.Responses;
using Application.Interfaces;
using Domain.Entities;

namespace Domain.Tests;

internal sealed class InMemoryExperienceRatingRepository : IExperienceRatingRepository
{
    public readonly List<ExperienceRating> Items = new();

    public int SaveCount { get; private set; }

    public Task AddAsync(
        ExperienceRating rating,
        CancellationToken cancellationToken = default)
    {
        Items.Add(rating);
        return Task.CompletedTask;
    }

    public Task<ExperienceRating?> GetBySessionAsync(
        Guid experienceProposalId,
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        var found = Items.FirstOrDefault(r =>
            r.ExperienceProposalId == experienceProposalId &&
            r.SessionId == sessionId);

        return Task.FromResult(found);
    }

    public Task<IReadOnlyList<ExperienceRating>> GetByExperienceProposalAsync(
        Guid experienceProposalId,
        CancellationToken cancellationToken = default)
    {
        IReadOnlyList<ExperienceRating> ratings = Items
            .Where(r => r.ExperienceProposalId == experienceProposalId)
            .OrderByDescending(r => r.CreatedAtUtc)
            .ThenBy(r => r.Id)
            .ToList();

        return Task.FromResult(ratings);
    }

    public Task<IReadOnlyDictionary<Guid, ExperienceRatingSummaryResponse>> GetSummariesByProposalIdsAsync(
        IReadOnlyCollection<Guid> experienceProposalIds,
        CancellationToken cancellationToken = default)
    {
        if (experienceProposalIds.Count == 0)
            return Task.FromResult<IReadOnlyDictionary<Guid, ExperienceRatingSummaryResponse>>(
                new Dictionary<Guid, ExperienceRatingSummaryResponse>());

        var distinctIds = experienceProposalIds.Distinct().ToHashSet();

        IReadOnlyDictionary<Guid, ExperienceRatingSummaryResponse> summaries = Items
            .Where(r => distinctIds.Contains(r.ExperienceProposalId))
            .GroupBy(r => r.ExperienceProposalId)
            .ToDictionary(
                g => g.Key,
                g =>
                {
                    var count = g.Count();
                    var sum = g.Sum(r => r.Score);
                    return new ExperienceRatingSummaryResponse(
                        g.Key,
                        Math.Round((decimal)sum / count, 1, MidpointRounding.AwayFromZero),
                        count);
                });

        return Task.FromResult(summaries);
    }

    public Task DeleteAsync(
        ExperienceRating rating,
        CancellationToken cancellationToken = default)
    {
        Items.Remove(rating);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(
        CancellationToken cancellationToken = default)
    {
        SaveCount++;
        return Task.CompletedTask;
    }

    public Task<ExperienceRating?> GetByIdAsync(
        Guid experienceProposalId,
        Guid ratingId,
        CancellationToken cancellationToken = default)
    {
        var found = Items.FirstOrDefault(r =>
            r.ExperienceProposalId == experienceProposalId &&
            r.Id == ratingId);

        return Task.FromResult(found);
    }
}