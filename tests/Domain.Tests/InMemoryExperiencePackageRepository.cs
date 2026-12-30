using Application.Interfaces;
using Domain.Entities;
using Domain.States;

namespace Domain.Tests;

internal sealed class InMemoryExperiencePackageRepository : IExperiencePackageRepository
{
    private readonly InMemoryItineraryRepository _itineraries;
    private readonly InMemoryExperienceProposalRepository _proposals;
    public readonly List<ExperiencePackage> Items = new();

    public int SaveCount { get; private set; }

    public InMemoryExperiencePackageRepository(
        InMemoryItineraryRepository itineraries,
        InMemoryExperienceProposalRepository proposals)
    {
        _itineraries = itineraries;
        _proposals = proposals;
    }

    public Task AddAsync(ExperiencePackage package, CancellationToken cancellationToken = default)
    {
        Items.Add(package);
        return Task.CompletedTask;
    }

    public Task<ExperiencePackage?> GetByIdAsync(
        Guid itineraryId,
        Guid packageId,
        CancellationToken cancellationToken = default)
    {
        var found = Items.FirstOrDefault(p => p.ItineraryId == itineraryId && p.Id == packageId);
        found?.RestoreState();
        return Task.FromResult(found);
    }

    public Task<IReadOnlyList<ExperiencePackage>> GetByItineraryAsync(
        Guid itineraryId,
        CancellationToken cancellationToken = default)
    {
        var list = Items
            .Where(p => p.ItineraryId == itineraryId)
            .OrderBy(p => p.CreatedAtUtc)
            .ThenBy(p => p.Id)
            .ToList();
        list.ForEach(p => p.RestoreState());
        return Task.FromResult<IReadOnlyList<ExperiencePackage>>(list);
    }

    public Task<IReadOnlyList<ExperiencePackage>> GetByOperatorAsync(
        Guid itineraryId,
        string operatorId,
        CancellationToken cancellationToken = default)
    {
        var trimmed = operatorId.Trim();
        var list = Items
            .Where(p => p.ItineraryId == itineraryId && string.Equals(p.OperatorId, trimmed, StringComparison.Ordinal))
            .OrderBy(p => p.CreatedAtUtc)
            .ThenBy(p => p.Id)
            .ToList();
        list.ForEach(p => p.RestoreState());
        return Task.FromResult<IReadOnlyList<ExperiencePackage>>(list);
    }

    public Task<IReadOnlyList<ExperiencePackage>> GetActiveContainingProposalAsync(
        Guid itineraryId,
        Guid proposalId,
        CancellationToken cancellationToken = default)
    {
        var list = Items
            .Where(p => p.ItineraryId == itineraryId && !p.IsWithdrawn && p.ContainsExperience(proposalId))
            .ToList();
        list.ForEach(p => p.RestoreState());
        return Task.FromResult<IReadOnlyList<ExperiencePackage>>(list);
    }

    public async Task<PackageSaveOutcome> TrySaveAsync(
        Guid itineraryId,
        Guid segmentId,
        string operatorId,
        IReadOnlyCollection<Guid> includedProposalIds,
        decimal packagePrice,
        CancellationToken cancellationToken = default)
    {
        var itinerary = _itineraries.Items.FirstOrDefault(i => i.Id == itineraryId);
        if (itinerary == null || itinerary.Status != ItineraryStatus.Published || !itinerary.ParticipationState.CanAcceptProposals)
            return PackageSaveOutcome.ParticipationClosed;

        if (!AreProposalsValid(itineraryId, segmentId, operatorId, includedProposalIds, packagePrice))
            return PackageSaveOutcome.IncludedProposalsChanged;

        await SaveChangesAsync(cancellationToken);
        return PackageSaveOutcome.Saved;
    }

    public async Task<PackageSaveOutcome> TrySaveModificationAsync(
        Guid itineraryId,
        Guid packageId,
        int newVersionNumber,
        Guid segmentId,
        string operatorId,
        IReadOnlyCollection<Guid> includedProposalIds,
        decimal packagePrice,
        CancellationToken cancellationToken = default)
    {
        var itinerary = _itineraries.Items.FirstOrDefault(i => i.Id == itineraryId);
        if (itinerary == null || itinerary.Status != ItineraryStatus.Published || !itinerary.ParticipationState.CanAcceptProposals)
            return PackageSaveOutcome.ParticipationClosed;

        var package = Items.FirstOrDefault(p => p.ItineraryId == itineraryId && p.Id == packageId && !p.IsWithdrawn);
        if (package == null)
            return PackageSaveOutcome.PackageStateChanged;

        if (package.Versions.Count(v => v.Status == PackageVersionStatus.PendingApproval) > 1)
            return PackageSaveOutcome.PendingModificationAlreadyExists;

        if (package.PendingVersion?.VersionNumber != newVersionNumber)
            return PackageSaveOutcome.PackageStateChanged;

        if (!AreProposalsValid(itineraryId, segmentId, operatorId, includedProposalIds, packagePrice))
            return PackageSaveOutcome.IncludedProposalsChanged;

        await SaveChangesAsync(cancellationToken);
        return PackageSaveOutcome.Saved;
    }

    public async Task<PackageSaveOutcome> TryApproveVersionAsync(
        Guid itineraryId,
        Guid packageId,
        Guid segmentId,
        string operatorId,
        IReadOnlyCollection<Guid> includedProposalIds,
        decimal packagePrice,
        ExperiencePackage package,
        ExperiencePackageVersion pendingVersion,
        ExperiencePackageVersion? previousApproved,
        string editorId,
        CancellationToken cancellationToken = default)
    {
        var existing = Items.FirstOrDefault(p => p.ItineraryId == itineraryId && p.Id == packageId && !p.IsWithdrawn);
        if (existing == null)
            return PackageSaveOutcome.PackageStateChanged;

        if (!AreProposalsValid(itineraryId, segmentId, operatorId, includedProposalIds, packagePrice))
            return PackageSaveOutcome.IncludedProposalsChanged;

        previousApproved?.Archive();
        pendingVersion.Approve(editorId);
        package.ClearRequiresUpdate();

        await SaveChangesAsync(cancellationToken);
        return PackageSaveOutcome.Saved;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        SaveCount++;
        return Task.CompletedTask;
    }

    private bool AreProposalsValid(
        Guid itineraryId,
        Guid segmentId,
        string operatorId,
        IReadOnlyCollection<Guid> includedProposalIds,
        decimal packagePrice)
    {
        var distinctIds = includedProposalIds.Distinct().ToHashSet();
        var matchingProposals = _proposals.Items
            .Where(p => p.ItineraryId == itineraryId
                && distinctIds.Contains(p.Id)
                && p.SegmentId == segmentId
                && string.Equals(p.OperatorId, operatorId, StringComparison.Ordinal)
                && p.Status == ProposalStatus.Approved)
            .ToList();

        return matchingProposals.Count == distinctIds.Count && packagePrice < matchingProposals.Sum(p => p.Price);
    }
}

