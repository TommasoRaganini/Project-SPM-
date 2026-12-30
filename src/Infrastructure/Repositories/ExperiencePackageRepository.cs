using Application.Interfaces;
using Domain.Entities;
using Domain.States;
using Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Repositories;

public class ExperiencePackageRepository : IExperiencePackageRepository
{
    private readonly ApplicationDbContext _context;

    public ExperiencePackageRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task AddAsync(
        ExperiencePackage package,
        CancellationToken cancellationToken = default)
    {
        await _context.ExperiencePackages.AddAsync(package, cancellationToken);
    }

    public async Task<ExperiencePackage?> GetByIdAsync(
        Guid itineraryId,
        Guid packageId,
        CancellationToken cancellationToken = default)
    {
        var package = await _context.ExperiencePackages
            .Include(p => p.Versions)
                .ThenInclude(v => v.Items)
            .AsSplitQuery()
            .FirstOrDefaultAsync(p => p.ItineraryId == itineraryId && p.Id == packageId, cancellationToken);

        package?.RestoreState();
        return package;
    }

    public async Task<IReadOnlyList<ExperiencePackage>> GetByItineraryAsync(
        Guid itineraryId,
        CancellationToken cancellationToken = default)
    {
        var packages = await _context.ExperiencePackages
            .Include(p => p.Versions)
                .ThenInclude(v => v.Items)
            .AsSplitQuery()
            .Where(p => p.ItineraryId == itineraryId)
            .OrderBy(p => p.CreatedAtUtc)
            .ThenBy(p => p.Id)
            .ToListAsync(cancellationToken);

        packages.ForEach(p => p.RestoreState());
        return packages;
    }

    public async Task<IReadOnlyList<ExperiencePackage>> GetByOperatorAsync(
        Guid itineraryId,
        string operatorId,
        CancellationToken cancellationToken = default)
    {
        var trimmedOperatorId = operatorId.Trim();
        var packages = await _context.ExperiencePackages
            .Include(p => p.Versions)
                .ThenInclude(v => v.Items)
            .AsSplitQuery()
            .Where(p => p.ItineraryId == itineraryId && p.OperatorId == trimmedOperatorId)
            .OrderBy(p => p.CreatedAtUtc)
            .ThenBy(p => p.Id)
            .ToListAsync(cancellationToken);

        packages.ForEach(p => p.RestoreState());
        return packages;
    }

    public async Task<IReadOnlyList<ExperiencePackage>> GetActiveContainingProposalAsync(
        Guid itineraryId,
        Guid proposalId,
        CancellationToken cancellationToken = default)
    {
        var packages = await _context.ExperiencePackages
            .Include(p => p.Versions)
                .ThenInclude(v => v.Items)
            .AsSplitQuery()
            .Where(p => p.ItineraryId == itineraryId
                && !p.IsWithdrawn
                && p.Versions.Any(v => v.Status == PackageVersionStatus.Approved
                    && v.Items.Any(i => i.ProposalId == proposalId)))
            .ToListAsync(cancellationToken);

        packages.ForEach(p => p.RestoreState());
        return packages;
    }

    /// <summary>
    /// US09 AC01, AC02, AC06: Keep participation open and included proposals approved/unchanged until committed.
    /// </summary>
    public async Task<PackageSaveOutcome> TrySaveAsync(
        Guid itineraryId,
        Guid segmentId,
        string operatorId,
        IReadOnlyCollection<Guid> includedProposalIds,
        decimal packagePrice,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

        if (!await PostgreSqlConcurrencyLocks.LockOpenItineraryAsync(_context, itineraryId, cancellationToken))
        {
            _context.ChangeTracker.Clear();
            return PackageSaveOutcome.ParticipationClosed;
        }

        if (!await PostgreSqlConcurrencyLocks.LockAndVerifyApprovedProposalsAsync(
            _context, itineraryId, segmentId, operatorId, includedProposalIds, packagePrice, cancellationToken))
        {
            _context.ChangeTracker.Clear();
            return PackageSaveOutcome.IncludedProposalsChanged;
        }

        // US09 AC03: Include the version in the concurrency check even when only its items changed.
        // Removed items are tracked as deleted and no longer appear in version.Items.
        var editedVersionIds = _context.ChangeTracker.Entries<ExperiencePackageVersionItem>()
            .Where(item => item.State is EntityState.Added or EntityState.Deleted)
            .Select(item => item.Entity.PackageVersionId)
            .ToHashSet();

        foreach (var version in _context.ChangeTracker.Entries<ExperiencePackageVersion>())
        {
            if (version.State == EntityState.Unchanged && editedVersionIds.Contains(version.Entity.Id))
                version.Property(v => v.Name).IsModified = true;
        }

        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return PackageSaveOutcome.Saved;
    }

    /// <summary>
    /// US10 AC01, AC02, AC06: Atomically persists a new PendingApproval modification version,
    /// enforcing open participation, no concurrent pending version, and unchanged approved proposals.
    /// </summary>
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
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

        if (!await PostgreSqlConcurrencyLocks.LockOpenItineraryAsync(_context, itineraryId, cancellationToken))
        {
            _context.ChangeTracker.Clear();
            return PackageSaveOutcome.ParticipationClosed;
        }

        if (!await PostgreSqlConcurrencyLocks.LockActivePackageAsync(_context, itineraryId, packageId, cancellationToken))
        {
            _context.ChangeTracker.Clear();
            return PackageSaveOutcome.PackageStateChanged;
        }

        // US10 AC06: Another request may have been submitted and reviewed since loading the package.
        // Recheck the latest persisted version while holding the package lock.
        var latest = await _context.ExperiencePackageVersions
            .Where(v => v.PackageId == packageId)
            .OrderByDescending(v => v.VersionNumber)
            .Select(v => new { v.VersionNumber, v.Status })
            .FirstOrDefaultAsync(cancellationToken);

        if (latest?.Status == PackageVersionStatus.PendingApproval)
        {
            _context.ChangeTracker.Clear();
            return PackageSaveOutcome.PendingModificationAlreadyExists;
        }

        if (latest == null || latest.VersionNumber + 1 != newVersionNumber)
        {
            _context.ChangeTracker.Clear();
            return PackageSaveOutcome.PackageStateChanged;
        }

        if (!await PostgreSqlConcurrencyLocks.LockAndVerifyApprovedProposalsAsync(
            _context, itineraryId, segmentId, operatorId, includedProposalIds, packagePrice, cancellationToken))
        {
            _context.ChangeTracker.Clear();
            return PackageSaveOutcome.IncludedProposalsChanged;
        }

        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return PackageSaveOutcome.Saved;
    }

    /// <summary>
    /// US10 AC03, AC07: Atomically re-validates included proposals (FOR SHARE), archives the previous
    /// Approved version and saves first (respecting PostgreSQL partial unique index), then approves
    /// the new version and commits.
    /// </summary>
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
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

        if (!await PostgreSqlConcurrencyLocks.LockActivePackageAsync(_context, itineraryId, packageId, cancellationToken))
        {
            _context.ChangeTracker.Clear();
            return PackageSaveOutcome.PackageStateChanged;
        }

        if (!await PostgreSqlConcurrencyLocks.LockAndVerifyApprovedProposalsAsync(
            _context, itineraryId, segmentId, operatorId, includedProposalIds, packagePrice, cancellationToken))
        {
            _context.ChangeTracker.Clear();
            return PackageSaveOutcome.IncludedProposalsChanged;
        }

        if (previousApproved != null)
        {
            previousApproved.Archive();
            await _context.SaveChangesAsync(cancellationToken);
        }

        pendingVersion.Approve(editorId);
        package.ClearRequiresUpdate();
        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return PackageSaveOutcome.Saved;
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        await _context.SaveChangesAsync(cancellationToken);
    }
}

