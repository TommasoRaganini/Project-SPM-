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
            .ToList();

        return Task.FromResult(ratings);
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