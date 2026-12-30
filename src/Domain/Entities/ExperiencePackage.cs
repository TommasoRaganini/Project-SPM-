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

    public bool HasPendingModification => ActiveApprovedVersion != null && PendingVersion != null;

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

        if (ActiveApprovedVersion != null)
        {
            if (HasPendingModification)
            {
                return Result<ExperiencePackageVersion>.Failure(
                    "A modification is already pending approval for this package. Wait for the editor's decision before submitting another change.");
            }

            return Result<ExperiencePackageVersion>.Failure(
                "Modifying an already approved package requires creating a new version pending approval.");
        }

        var pending = PendingVersion;
        if (pending == null)
        {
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
    /// Creates a new PendingApproval version to modify an already Approved package (US10 AC01, AC02, AC06, AC08).
    /// Supports partial updates: omitted fields inherit values from the active Approved version.
    /// </summary>
    public Result<ExperiencePackageVersion> RequestModification(
        string? name,
        decimal? price,
        IReadOnlyList<ExperienceProposal>? resolvedProposals,
        IReadOnlyCollection<ExperienceProposal> itineraryProposals,
        DateTime? createdAtUtc = null)
    {
        if (IsWithdrawn)
            return Result<ExperiencePackageVersion>.Failure("A withdrawn package cannot be modified.");

        var active = ActiveApprovedVersion;
        if (active == null)
            return Result<ExperiencePackageVersion>.Failure(
                "Only an approved package can be modified through a new version.");

        if (HasPendingModification)
            return Result<ExperiencePackageVersion>.Conflict(
                "A modification is already pending approval for this package. Only one modification can be pending at a time.");

        var effectiveName = name ?? active.Name;
        var effectivePrice = price ?? active.Price;

        IReadOnlyList<ExperienceProposal> effectiveProposals;
        if (resolvedProposals != null)
        {
            effectiveProposals = resolvedProposals;
        }
        else
        {
            var proposalsById = itineraryProposals.ToDictionary(p => p.Id);
            var inherited = new List<ExperienceProposal>(active.Items.Count);
            foreach (var item in active.Items)
            {
                if (!proposalsById.TryGetValue(item.ProposalId, out var proposal))
                {
                    return Result<ExperiencePackageVersion>.Failure(
                        "One or more included experiences in the active package were not found.");
                }
                inherited.Add(proposal);
            }
            effectiveProposals = inherited;
        }

        if (!RequiresUpdate)
        {
            var trimmedName = effectiveName.Trim();
            var activeIds = active.Items.Select(i => i.ProposalId).ToHashSet();
            var effectiveIds = effectiveProposals.Select(p => p.Id).ToHashSet();

            if (string.Equals(trimmedName, active.Name, StringComparison.Ordinal) &&
                effectivePrice == active.Price &&
                effectiveIds.SetEquals(activeIds))
            {
                return Result<ExperiencePackageVersion>.Failure(
                    "No changes were specified compared to the active approved package version.");
            }
        }

        var nextVersionNumber = _versions.Max(v => v.VersionNumber) + 1;
        var versionResult = ExperiencePackageVersion.Create(
            Id,
            nextVersionNumber,
            effectiveName,
            effectivePrice,
            OperatorId,
            effectiveProposals,
            ItineraryId,
            SegmentId,
            createdAtUtc);

        if (versionResult.IsFailure)
            return Result<ExperiencePackageVersion>.Failure(versionResult.Errors);

        _versions.Add(versionResult.Value!);
        return Result<ExperiencePackageVersion>.Success(versionResult.Value!);
    }

    /// <summary>
    /// Validates a PendingApproval package version before editor approval (US10 AC03, AC07, AC08).
    /// </summary>
    public Result<(ExperiencePackageVersion PendingVersion, ExperiencePackageVersion? PreviousApprovedVersion)>
        ValidatePendingVersionForApproval(
            Guid versionId,
            string? editorId,
            IReadOnlyCollection<ExperienceProposal> itineraryProposals)
    {
        if (IsWithdrawn)
            return Result<(ExperiencePackageVersion, ExperiencePackageVersion?)>.Failure(
                "A withdrawn package cannot be approved.");

        var version = _versions.FirstOrDefault(v => v.Id == versionId);
        if (version == null)
            return Result<(ExperiencePackageVersion, ExperiencePackageVersion?)>.NotFound(
                "Package version not found.");

        if (!version.State.CanBeEvaluatedByEditor)
            return Result<(ExperiencePackageVersion, ExperiencePackageVersion?)>.Failure(
                "Only a package version in PendingApproval status can be approved.");

        if (string.IsNullOrWhiteSpace(editorId))
            return Result<(ExperiencePackageVersion, ExperiencePackageVersion?)>.Failure(
                "Editor identifier is required.");

        if (editorId.Trim().Length > ExperiencePackageVersion.MaxEditorIdLength)
            return Result<(ExperiencePackageVersion, ExperiencePackageVersion?)>.Failure(
                $"Editor identifier cannot exceed {ExperiencePackageVersion.MaxEditorIdLength} characters.");

        var proposalsById = itineraryProposals.ToDictionary(p => p.Id);
        var resolved = new List<ExperienceProposal>(version.Items.Count);
        foreach (var item in version.Items)
        {
            if (!proposalsById.TryGetValue(item.ProposalId, out var proposal) ||
                proposal.ItineraryId != ItineraryId ||
                proposal.SegmentId != SegmentId ||
                !string.Equals(proposal.OperatorId, OperatorId, StringComparison.Ordinal) ||
                proposal.Status != ProposalStatus.Approved)
            {
                return Result<(ExperiencePackageVersion, ExperiencePackageVersion?)>.Failure(
                    "One or more included experiences are no longer approved or their prices changed so the package price is no longer valid.");
            }
            resolved.Add(proposal);
        }

        var priceValidation = ExperiencePackageVersion.ValidatePrice(version.Price, resolved);
        if (priceValidation.IsFailure)
        {
            return Result<(ExperiencePackageVersion, ExperiencePackageVersion?)>.Failure(
                "One or more included experiences are no longer approved or their prices changed so the package price is no longer valid.");
        }

        return Result<(ExperiencePackageVersion, ExperiencePackageVersion?)>.Success(
            (version, ActiveApprovedVersion));
    }

    /// <summary>
    /// Approves a PendingApproval version, archiving any previous Approved version and clearing RequiresUpdate (US10 AC03, AC07, AC08).
    /// </summary>
    public Result<ExperiencePackageVersion> ApproveVersion(
        Guid versionId,
        string? editorId,
        IReadOnlyCollection<ExperienceProposal> itineraryProposals,
        DateTime? reviewedAtUtc = null)
    {
        var validation = ValidatePendingVersionForApproval(versionId, editorId, itineraryProposals);
        if (validation.IsFailure)
            return Result<ExperiencePackageVersion>.Failure(validation.Errors);

        var (pending, previous) = validation.Value;
        previous?.Archive();

        var approveResult = pending.Approve(editorId, reviewedAtUtc);
        if (approveResult.IsFailure)
            return approveResult;

        ClearRequiresUpdate();
        return Result<ExperiencePackageVersion>.Success(pending);
    }

    /// <summary>
    /// Rejects a PendingApproval version with an explanatory reason while leaving any active Approved version untouched (US10 AC03, AC08).
    /// </summary>
    public Result<ExperiencePackageVersion> RejectVersion(
        Guid versionId,
        string? editorId,
        string? reason,
        DateTime? reviewedAtUtc = null)
    {
        if (IsWithdrawn)
            return Result<ExperiencePackageVersion>.Failure("A withdrawn package cannot be rejected.");

        var version = _versions.FirstOrDefault(v => v.Id == versionId);
        if (version == null)
            return Result<ExperiencePackageVersion>.NotFound("Package version not found.");

        return version.Reject(editorId, reason, reviewedAtUtc);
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
            return Result<ExperiencePackage>.Forbidden("Only the owning operator can delete this package.");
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

    public bool IsOwnedBy(string? operatorId) =>
        !string.IsNullOrWhiteSpace(operatorId) &&
        string.Equals(OperatorId, operatorId.Trim(), StringComparison.Ordinal);

    /// <summary>
    /// Resolves and validates the proposals to include in a package on the given itinerary segment.
    /// </summary>
    public static Result<IReadOnlyList<ExperienceProposal>> ResolveProposalsForPackage(
        IReadOnlyList<Guid>? proposalIds,
        IReadOnlyCollection<ExperienceProposal> itineraryProposals,
        Guid itineraryId,
        Guid segmentId,
        string operatorId)
    {
        if (proposalIds == null || proposalIds.Count < 2)
            return Result<IReadOnlyList<ExperienceProposal>>.Failure(
                "A package must include at least two distinct approved experiences.");

        if (proposalIds.Distinct().Count() != proposalIds.Count)
            return Result<IReadOnlyList<ExperienceProposal>>.Failure(
                "A package cannot contain duplicate experiences.");

        var resolved = new List<ExperienceProposal>(proposalIds.Count);
        var errors = new List<string>();
        var proposalsById = itineraryProposals.ToDictionary(p => p.Id);

        foreach (var proposalId in proposalIds)
        {
            if (proposalId == Guid.Empty || !proposalsById.TryGetValue(proposalId, out var proposal))
            {
                errors.Add($"Experience proposal '{proposalId}' was not found in this itinerary.");
                continue;
            }

            resolved.Add(proposal);
        }

        if (errors.Count > 0)
            return Result<IReadOnlyList<ExperienceProposal>>.Failure(errors);

        if (resolved.Any(p => !string.Equals(p.OperatorId, operatorId, StringComparison.Ordinal)))
            return Result<IReadOnlyList<ExperienceProposal>>.Forbidden(
                "An operator can only include their own experiences in a package.");

        if (resolved.Any(p => p.ItineraryId != itineraryId || p.SegmentId != segmentId))
            return Result<IReadOnlyList<ExperienceProposal>>.Failure(
                "All included experiences must belong to the same segment of the itinerary.");

        if (resolved.Any(p => p.Status != ProposalStatus.Approved))
            return Result<IReadOnlyList<ExperienceProposal>>.Failure(
                "All included experiences must be in Approved status.");

        return Result<IReadOnlyList<ExperienceProposal>>.Success(resolved);
    }

    public void RestoreState()
    {
        foreach (var version in _versions)
        {
            version.RestoreState();
        }
    }
}

