
using Application.Interfaces;
using Domain.Entities;
using Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Repositories;

public class ExperienceProposalRepository : IExperienceProposalRepository
{
    private readonly ApplicationDbContext _context;

    public ExperienceProposalRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task AddAsync(
        ExperienceProposal proposal,
        CancellationToken cancellationToken = default)
    {
        await _context.ExperienceProposals.AddAsync(proposal, cancellationToken);
    }

    public async Task<ExperienceProposal?> GetByIdAsync(
        Guid itineraryId,
        Guid proposalId,
        CancellationToken cancellationToken = default)
    {
        var proposal = await _context.ExperienceProposals
            .Include(p => p.TimeSlots)
            .FirstOrDefaultAsync(
                p => p.ItineraryId == itineraryId && p.Id == proposalId,
                cancellationToken);

        proposal?.RestoreState();
        return proposal;
    }

    /// <summary>
    /// US13:
    /// Retrieves an experience proposal using only its identifier,
    /// allowing tourists to access an experience for rating.
    /// </summary>
    public async Task<ExperienceProposal?> GetByIdAsync(
        Guid proposalId,
        CancellationToken cancellationToken = default)
    {
        var proposal = await _context.ExperienceProposals
            .Include(p => p.TimeSlots)
            .FirstOrDefaultAsync(
                p => p.Id == proposalId,
                cancellationToken);

        proposal?.RestoreState();
        return proposal;
    }

    public async Task<IReadOnlyList<ExperienceProposal>> GetByItineraryAsync(
        Guid itineraryId,
        CancellationToken cancellationToken = default)
    {
        var proposals = await _context.ExperienceProposals
            .Include(p => p.TimeSlots)
            .Where(p => p.ItineraryId == itineraryId)
            .OrderBy(p => p.CreatedAtUtc)
            .ThenBy(p => p.Id)
            .ToListAsync(cancellationToken);

        proposals.ForEach(p => p.RestoreState());
        return proposals;
    }

    public async Task<IReadOnlyList<ExperienceProposal>> GetByIdsAsync(
        Guid itineraryId,
        IReadOnlyCollection<Guid> proposalIds,
        CancellationToken cancellationToken = default)
    {
        if (proposalIds.Count == 0)
            return Array.Empty<ExperienceProposal>();

        var distinctIds = proposalIds.Distinct().ToList();

        var proposals = await _context.ExperienceProposals
            .Include(p => p.TimeSlots)
            .Where(p => p.ItineraryId == itineraryId && distinctIds.Contains(p.Id))
            .ToListAsync(cancellationToken);

        proposals.ForEach(p => p.RestoreState());
        return proposals;
    }

    /// <summary>
    /// US07 AC08: Keep participation open until the proposal and its time slots are committed.
    /// </summary>
    public async Task<bool> TrySaveWithOpenParticipationAsync(
        Guid itineraryId,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

        if (!await PostgreSqlConcurrencyLocks.LockOpenItineraryAsync(
            _context,
            itineraryId,
            cancellationToken))
        {
            _context.ChangeTracker.Clear();
            return false;
        }

        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return true;
    }

    public async Task SaveChangesAsync(
        CancellationToken cancellationToken = default)
    {
        await _context.SaveChangesAsync(cancellationToken);
    }
}
