
using Application.Interfaces;
using Domain.Entities;
using Domain.States;

namespace Domain.Tests;

internal sealed class InMemoryExperienceProposalRepository : IExperienceProposalRepository
{
    private readonly InMemoryItineraryRepository _itineraries;
    public readonly List<ExperienceProposal> Items = new();

    public int SaveCount { get; private set; }

    public InMemoryExperienceProposalRepository(InMemoryItineraryRepository itineraries)
    {
        _itineraries = itineraries;
    }

    public Task AddAsync(
        ExperienceProposal proposal,
        CancellationToken cancellationToken = default)
    {
        Items.Add(proposal);
        return Task.CompletedTask;
    }

    public Task<ExperienceProposal?> GetByIdAsync(
        Guid itineraryId,
        Guid proposalId,
        CancellationToken cancellationToken = default)
    {
        var found = Items.FirstOrDefault(
            p => p.ItineraryId == itineraryId && p.Id == proposalId);

        found?.RestoreState();
        return Task.FromResult(found);
    }

    /// <summary>
    /// US13:
    /// Retrieves an experience proposal using only its identifier,
    /// allowing the rating functionality to find the experience.
    /// </summary>
    public Task<ExperienceProposal?> GetByIdAsync(
        Guid proposalId,
        CancellationToken cancellationToken = default)
    {
        var found = Items.FirstOrDefault(p => p.Id == proposalId);

        found?.RestoreState();
        return Task.FromResult(found);
    }

    public Task<IReadOnlyList<ExperienceProposal>> GetByItineraryAsync(
        Guid itineraryId,
        CancellationToken cancellationToken = default)
    {
        var list = Items
            .Where(p => p.ItineraryId == itineraryId)
            .OrderBy(p => p.CreatedAtUtc)
            .ThenBy(p => p.Id)
            .ToList();

        list.ForEach(p => p.RestoreState());

        return Task.FromResult<IReadOnlyList<ExperienceProposal>>(list);
    }

    public Task<IReadOnlyList<ExperienceProposal>> GetByIdsAsync(
        Guid itineraryId,
        IReadOnlyCollection<Guid> proposalIds,
        CancellationToken cancellationToken = default)
    {
        var distinct = proposalIds.Distinct().ToHashSet();

        var list = Items
            .Where(p => p.ItineraryId == itineraryId && distinct.Contains(p.Id))
            .ToList();

        list.ForEach(p => p.RestoreState());

        return Task.FromResult<IReadOnlyList<ExperienceProposal>>(list);
    }

    public async Task<bool> TrySaveWithOpenParticipationAsync(
        Guid itineraryId,
        CancellationToken cancellationToken = default)
    {
        if (!_itineraries.Items.Any(
            i => i.Id == itineraryId && i.ParticipationState.CanAcceptProposals))
        {
            Items.RemoveAll(
                p => p.ItineraryId == itineraryId && p.CreatedAtUtc == DateTime.MinValue);

            return false;
        }

        await SaveChangesAsync(cancellationToken);
        return true;
    }

    public Task SaveChangesAsync(
        CancellationToken cancellationToken = default)
    {
        SaveCount++;
        return Task.CompletedTask;
    }
}
