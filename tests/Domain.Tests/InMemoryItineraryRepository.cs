using Application.Interfaces;
using Domain.Entities;
using Domain.States;

namespace Domain.Tests;

internal sealed class InMemoryItineraryRepository : IItineraryRepository
{
    public readonly List<Itinerary> Items = new();

    public int SaveCount { get; private set; }

    public Task AddAsync(Itinerary itinerary, CancellationToken cancellationToken = default)
    {
        Items.Add(itinerary);
        return Task.CompletedTask;
    }

    public Task<Itinerary?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var found = Items.FirstOrDefault(i => i.Id == id);
        found?.RestoreState();
        return Task.FromResult(found);
    }

    public Task<IReadOnlyList<Itinerary>> GetPublicCatalogAsync(CancellationToken cancellationToken = default)
    {
        var list = Items.Where(i => i.Status == ItineraryStatus.Published).ToList();
        list.ForEach(i => i.RestoreState());
        return Task.FromResult<IReadOnlyList<Itinerary>>(list);
    }

    public Task<IReadOnlyList<Itinerary>> GetOpenForParticipationAsync(CancellationToken cancellationToken = default)
    {
        var list = Items
            .Where(i => i.Status == ItineraryStatus.Published && i.ParticipationStatus == ParticipationStatus.Open)
            .ToList();
        list.ForEach(i => i.RestoreState());
        return Task.FromResult<IReadOnlyList<Itinerary>>(list);
    }

    public async Task<bool> TrySaveProposalAsync(Guid itineraryId, CancellationToken cancellationToken = default)
    {
        if (!Items.Any(i => i.Id == itineraryId && i.ParticipationState.CanAcceptProposals))
            return false;

        await SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<PackageSaveOutcome> TrySavePackageAsync(
        Guid itineraryId,
        Guid segmentId,
        string operatorId,
        IReadOnlyCollection<Guid> includedProposalIds,
        decimal packagePrice,
        CancellationToken cancellationToken = default)
    {
        var itinerary = Items.FirstOrDefault(i => i.Id == itineraryId);
        if (itinerary == null || itinerary.Status != ItineraryStatus.Published || !itinerary.ParticipationState.CanAcceptProposals)
            return PackageSaveOutcome.ParticipationClosed;

        var distinctIds = includedProposalIds.Distinct().ToHashSet();
        var matchingProposals = itinerary.Proposals
            .Where(p => distinctIds.Contains(p.Id)
                && p.SegmentId == segmentId
                && string.Equals(p.OperatorId, operatorId, StringComparison.Ordinal)
                && p.Status == ProposalStatus.Approved)
            .ToList();

        if (matchingProposals.Count != distinctIds.Count || packagePrice >= matchingProposals.Sum(p => p.Price))
            return PackageSaveOutcome.IncludedProposalsChanged;

        await SaveChangesAsync(cancellationToken);
        return PackageSaveOutcome.Saved;
    }

    public async Task<PackageSaveOutcome> TrySavePackageModificationAsync(
        Guid itineraryId,
        Guid packageId,
        int newVersionNumber,
        Guid segmentId,
        string operatorId,
        IReadOnlyCollection<Guid> includedProposalIds,
        decimal packagePrice,
        CancellationToken cancellationToken = default)
    {
        var itinerary = Items.FirstOrDefault(i => i.Id == itineraryId);
        if (itinerary == null || itinerary.Status != ItineraryStatus.Published || !itinerary.ParticipationState.CanAcceptProposals)
            return PackageSaveOutcome.ParticipationClosed;

        var package = itinerary.Packages.FirstOrDefault(p => p.Id == packageId && !p.IsWithdrawn);
        if (package == null)
            return PackageSaveOutcome.PackageStateChanged;

        if (package.Versions.Count(v => v.Status == PackageVersionStatus.PendingApproval) > 1)
            return PackageSaveOutcome.PendingModificationAlreadyExists;

        if (package.PendingVersion?.VersionNumber != newVersionNumber)
            return PackageSaveOutcome.PackageStateChanged;

        var distinctIds = includedProposalIds.Distinct().ToHashSet();
        var matchingProposals = itinerary.Proposals
            .Where(p => distinctIds.Contains(p.Id)
                && p.SegmentId == segmentId
                && string.Equals(p.OperatorId, operatorId, StringComparison.Ordinal)
                && p.Status == ProposalStatus.Approved)
            .ToList();

        if (matchingProposals.Count != distinctIds.Count || packagePrice >= matchingProposals.Sum(p => p.Price))
            return PackageSaveOutcome.IncludedProposalsChanged;

        await SaveChangesAsync(cancellationToken);
        return PackageSaveOutcome.Saved;
    }

    public async Task<PackageSaveOutcome> TryApprovePackageVersionAsync(
        Guid itineraryId,
        Guid packageId,
        Guid segmentId,
        string operatorId,
        IReadOnlyCollection<Guid> includedProposalIds,
        decimal packagePrice,
        Action? archivePrevious,
        Action approveNew,
        CancellationToken cancellationToken = default)
    {
        var itinerary = Items.FirstOrDefault(i => i.Id == itineraryId);
        var package = itinerary?.Packages.FirstOrDefault(p => p.Id == packageId && !p.IsWithdrawn);
        if (itinerary == null || package == null)
            return PackageSaveOutcome.PackageStateChanged;

        var distinctIds = includedProposalIds.Distinct().ToHashSet();
        var matchingProposals = itinerary.Proposals
            .Where(p => distinctIds.Contains(p.Id)
                && p.SegmentId == segmentId
                && string.Equals(p.OperatorId, operatorId, StringComparison.Ordinal)
                && p.Status == ProposalStatus.Approved)
            .ToList();

        if (matchingProposals.Count != distinctIds.Count || packagePrice >= matchingProposals.Sum(p => p.Price))
            return PackageSaveOutcome.IncludedProposalsChanged;

        if (archivePrevious != null)
        {
            archivePrevious();
            await SaveChangesAsync(cancellationToken);
        }

        approveNew();
        await SaveChangesAsync(cancellationToken);
        return PackageSaveOutcome.Saved;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        SaveCount++;
        return Task.CompletedTask;
    }
}
