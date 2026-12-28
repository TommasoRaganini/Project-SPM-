using Domain.Common;
using Domain.States;

namespace Domain.Entities;

/// <summary>
/// Logical identity of an operator's experience package scoped to an itinerary segment.
/// Carries version snapshots (ExperiencePackageVersion) to support US10 without refactoring.
/// </summary>
public class ExperiencePackage
{
    public const int MaxOperatorIdLength = 100;

    public Guid Id { get; private set; }
    public Guid ItineraryId { get; private set; }
    public Guid SegmentId { get; private set; }
    public string OperatorId { get; private set; } = string.Empty;
    public DateTime CreatedAtUtc { get; private set; }
    public bool IsWithdrawn { get; private set; }
    public DateTime? WithdrawnAtUtc { get; private set; }
    public bool RequiresUpdate { get; private set; }
    public string? RequiresUpdateReason { get; private set; }
    public DateTime? RequiresUpdateSinceUtc { get; private set; }

    private readonly List<ExperiencePackageVersion> _versions = new();
    public IReadOnlyCollection<ExperiencePackageVersion> Versions => _versions.AsReadOnly();

    public ExperiencePackageVersion? ActiveApprovedVersion =>
        IsWithdrawn ? null : _versions.FirstOrDefault(v => v.Status == PackageVersionStatus.Approved);

    public ExperiencePackageVersion? PendingVersion =>
        IsWithdrawn ? null : _versions.FirstOrDefault(v => v.Status == PackageVersionStatus.PendingApproval);

    public ExperiencePackageVersion CurrentVersion =>
        ActiveApprovedVersion
        ?? PendingVersion
        ?? LatestVersion;

    public ExperiencePackageVersion LatestVersion =>
        _versions.OrderByDescending(v => v.VersionNumber).First();

    public bool HasPendingModification => PendingVersion != null;

    // Private constructor for EF Core materialization
    private ExperiencePackage()
    {
    }

    public static Result<ExperiencePackage> Create(
        Guid itineraryId,
        Guid segmentId,
        string? operatorId,
        string? name,
        decimal? price,
        IReadOnlyList<ExperienceProposal> resolvedProposals,
        DateTime? createdAtUtc = null)
    {
        var errors = new List<string>();

        if (itineraryId == Guid.Empty)
            errors.Add("Itinerary identifier is required.");

        if (segmentId == Guid.Empty)
            errors.Add("Segment identifier is required.");

        if (string.IsNullOrWhiteSpace(operatorId))
            errors.Add("Operator identifier is required.");
        else if (operatorId.Trim().Length > MaxOperatorIdLength)
            errors.Add($"Operator identifier cannot exceed {MaxOperatorIdLength} characters.");

        if (errors.Count > 0)
            return Result<ExperiencePackage>.Failure(errors);

        var now = createdAtUtc ?? DateTime.UtcNow;
        var package = new ExperiencePackage
        {
            Id = Guid.NewGuid(),
            ItineraryId = itineraryId,
            SegmentId = segmentId,
            OperatorId = operatorId!.Trim(),
            CreatedAtUtc = now,
            IsWithdrawn = false
        };

        var versionResult = ExperiencePackageVersion.Create(
            package.Id,
            versionNumber: 1,
            name,
            price,
            package.OperatorId,
            resolvedProposals,
            itineraryId,
            segmentId,
            now);

        if (versionResult.IsFailure)
            return Result<ExperiencePackage>.Failure(versionResult.Errors);

        package._versions.Add(versionResult.Value!);

        return Result<ExperiencePackage>.Success(package);
    }

    /// <summary>
    /// Evaluates whether the package is currently selectable by tourists (US09 AC03, AC06).
    /// Dynamic check: not withdrawn, has active Approved version, all included proposals Approved,
    /// and package price remains strictly lower than the sum of their current prices.
    /// </summary>
    public PackageAvailability EvaluateAvailability(IReadOnlyCollection<ExperienceProposal> itineraryProposals)
    {
        if (IsWithdrawn)
            return new PackageAvailability(false, "The package has been withdrawn.", Array.Empty<Guid>());

        var active = ActiveApprovedVersion;
        if (active == null)
            return new PackageAvailability(false, "The package is not approved.", Array.Empty<Guid>());

        if (RequiresUpdate)
        {
            var reason = string.IsNullOrWhiteSpace(RequiresUpdateReason)
                ? "The package requires an update because one or more included experiences changed status."
                : RequiresUpdateReason;
            return new PackageAvailability(false, reason, Array.Empty<Guid>());
        }

        var proposalsById = itineraryProposals.ToDictionary(p => p.Id);
        var unavailableIds = new List<Guid>();
        var currentSum = 0m;

        foreach (var item in active.Items)
        {
            if (!proposalsById.TryGetValue(item.ProposalId, out var proposal) ||
                proposal.Status != ProposalStatus.Approved)
            {
                unavailableIds.Add(item.ProposalId);
            }
            else
            {
                currentSum += proposal.Price;
            }
        }

        if (unavailableIds.Count > 0)
        {
            return new PackageAvailability(
                false,
                "One or more included experiences are no longer approved or available.",
                unavailableIds);
        }

        if (active.Price >= currentSum)
        {
            return new PackageAvailability(
                false,
                "The package price is no longer lower than the sum of the included experiences.",
                Array.Empty<Guid>());
        }

        return new PackageAvailability(true, null, Array.Empty<Guid>());
    }

    /// <summary>
    /// In-place modification of a package that only has a PendingApproval version (US09 AC07).
    /// Approved packages must go through the US10 versioned modification workflow.
    /// </summary>
    public Result<ExperiencePackageVersion> UpdatePendingVersion(
        string? name,
        decimal? price,
        IReadOnlyList<ExperienceProposal> resolvedProposals)
    {
        if (IsWithdrawn)
            return Result<ExperiencePackageVersion>.Failure("A withdrawn package cannot be modified.");

        var pending = PendingVersion;
        if (pending == null)
        {
            if (ActiveApprovedVersion != null)
            {
                return Result<ExperiencePackageVersion>.Failure(
                    "Modifying an already approved package requires creating a new version pending approval.");
            }

            return Result<ExperiencePackageVersion>.Failure(
                "Only a package in PendingApproval status can be modified in place.");
        }

        return pending.UpdateInPlace(
            name,
            price,
            resolvedProposals,
            ItineraryId,
            SegmentId,
            OperatorId);
    }

    /// <summary>
    /// Soft-deletes the package by withdrawing it and its active/pending versions while preserving
    /// Rejected and Archived versions for US10 audit history (US09 AC07).
    /// </summary>
    public Result<ExperiencePackage> Withdraw(string? operatorId, DateTime? withdrawnAtUtc = null)
    {
        if (string.IsNullOrWhiteSpace(operatorId) ||
            !string.Equals(OperatorId, operatorId.Trim(), StringComparison.Ordinal))
        {
            return Result<ExperiencePackage>.Failure("Only the owning operator can delete this package.");
        }

        if (IsWithdrawn)
            return Result<ExperiencePackage>.Failure("This package has already been withdrawn.");

        IsWithdrawn = true;
        WithdrawnAtUtc = withdrawnAtUtc ?? DateTime.UtcNow;

        foreach (var version in _versions)
        {
            if (version.State.CanBeWithdrawnByOperator &&
                (version.Status == PackageVersionStatus.PendingApproval ||
                 version.Status == PackageVersionStatus.Approved))
            {
                version.Withdraw();
            }
        }

        return Result<ExperiencePackage>.Success(this);
    }

    public bool ContainsExperience(Guid proposalId) =>
        ActiveApprovedVersion?.Items.Any(i => i.ProposalId == proposalId) == true;

    /// <summary>
    /// Marks this package as requiring an update until a new version is approved (US09 AC06, US10 AC07).
    /// </summary>
    public void MarkRequiresUpdate(string reason, DateTime? sinceUtc = null)
    {
        if (IsWithdrawn || ActiveApprovedVersion == null)
            return;

        RequiresUpdate = true;
        RequiresUpdateReason = string.IsNullOrWhiteSpace(reason)
            ? "One or more included experiences were withdrawn or returned to PendingApproval. Update the package to make it selectable again."
            : reason.Trim();
        RequiresUpdateSinceUtc ??= sinceUtc ?? DateTime.UtcNow;
    }

    /// <summary>
    /// Clears the RequiresUpdate flag once a replacement version is approved (US10 AC07).
    /// </summary>
    public void ClearRequiresUpdate()
    {
        RequiresUpdate = false;
        RequiresUpdateReason = null;
        RequiresUpdateSinceUtc = null;
    }

    public void RestoreState()
    {
        foreach (var version in _versions)
        {
            version.RestoreState();
        }
    }
}

