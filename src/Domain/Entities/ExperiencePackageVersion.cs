using System.Globalization;
using Domain.Common;
using Domain.States;

namespace Domain.Entities;

/// <summary>
/// Represents an immutable-after-review snapshot of an experience package (US09, foundation for US10 versioning).
/// </summary>
public class ExperiencePackageVersion
{
    public const int MaxNameLength = 200;
    public const int MaxOperatorIdLength = 100;
    public const int MaxEditorIdLength = 100;
    public const int MaxOutcomeReasonLength = 1000;
    public const decimal MaxPrice = 99_999_999.99m;

    public Guid Id { get; private set; }
    public Guid PackageId { get; private set; }
    public int VersionNumber { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public decimal Price { get; private set; }
    public PackageVersionStatus Status { get; private set; }
    public string AuthorOperatorId { get; private set; } = string.Empty;
    public DateTime CreatedAtUtc { get; private set; }
    public string? ReviewedByEditorId { get; private set; }
    public DateTime? ReviewedAtUtc { get; private set; }
    public string? OutcomeReason { get; private set; }

    private readonly List<ExperiencePackageVersionItem> _items = new();
    public IReadOnlyCollection<ExperiencePackageVersionItem> Items => _items.AsReadOnly();

    private IPackageVersionState _state = null!;
    public IPackageVersionState State => _state ??= CreateState(Status);

    // Private constructor for EF Core materialization
    private ExperiencePackageVersion()
    {
    }

    public static Result<ExperiencePackageVersion> Create(
        Guid packageId,
        int versionNumber,
        string? name,
        decimal? price,
        string? authorOperatorId,
        IReadOnlyList<ExperienceProposal> resolvedProposals,
        Guid itineraryId,
        Guid segmentId,
        DateTime? createdAtUtc = null)
    {
        var errors = new List<string>();

        if (packageId == Guid.Empty)
            errors.Add("Package identifier is required.");

        if (versionNumber < 1)
            errors.Add("Version number must be greater than or equal to 1.");

        if (string.IsNullOrWhiteSpace(authorOperatorId))
            errors.Add("Author operator identifier is required.");
        else if (authorOperatorId.Trim().Length > MaxOperatorIdLength)
            errors.Add($"Author operator identifier cannot exceed {MaxOperatorIdLength} characters.");

        var validationErrors = ValidateVersionData(
            name,
            price,
            resolvedProposals,
            itineraryId,
            segmentId,
            authorOperatorId?.Trim() ?? string.Empty);

        errors.AddRange(validationErrors);

        if (errors.Count > 0)
            return Result<ExperiencePackageVersion>.Failure(errors);

        var version = new ExperiencePackageVersion
        {
            Id = Guid.NewGuid(),
            PackageId = packageId,
            VersionNumber = versionNumber,
            Name = name!.Trim(),
            Price = price!.Value,
            AuthorOperatorId = authorOperatorId!.Trim(),
            CreatedAtUtc = createdAtUtc ?? DateTime.UtcNow
        };

        foreach (var proposal in resolvedProposals)
        {
            var itemResult = ExperiencePackageVersionItem.Create(version.Id, proposal.Id);
            if (itemResult.IsFailure)
                return Result<ExperiencePackageVersion>.Failure(itemResult.Errors);

            version._items.Add(itemResult.Value!);
        }

        version.TransitionTo(new PendingApprovalPackageVersionState());

        return Result<ExperiencePackageVersion>.Success(version);
    }

    /// <summary>
    /// Updates this package version in place while it is still PendingApproval (US09 AC07).
    /// Diffs the item collection to avoid EF Core duplicate-key tracking issues.
    /// </summary>
    public Result<ExperiencePackageVersion> UpdateInPlace(
        string? name,
        decimal? price,
        IReadOnlyList<ExperienceProposal> resolvedProposals,
        Guid itineraryId,
        Guid segmentId,
        string operatorId)
    {
        if (!State.CanBeEditedInPlace)
            return Result<ExperiencePackageVersion>.Failure(
                "Only a package version in PendingApproval status can be edited in place.");

        var validationErrors = ValidateVersionData(
            name,
            price,
            resolvedProposals,
            itineraryId,
            segmentId,
            operatorId);

        if (validationErrors.Count > 0)
            return Result<ExperiencePackageVersion>.Failure(validationErrors);

        Name = name!.Trim();
        Price = price!.Value;

        var desiredIds = resolvedProposals.Select(p => p.Id).ToHashSet();
        _items.RemoveAll(existing => !desiredIds.Contains(existing.ProposalId));

        var existingIds = _items.Select(i => i.ProposalId).ToHashSet();
        foreach (var proposalId in desiredIds)
        {
            if (existingIds.Contains(proposalId))
                continue;

            var itemResult = ExperiencePackageVersionItem.Create(Id, proposalId);
            if (itemResult.IsFailure)
                return Result<ExperiencePackageVersion>.Failure(itemResult.Errors);

            _items.Add(itemResult.Value!);
        }

        return Result<ExperiencePackageVersion>.Success(this);
    }

    public Result<ExperiencePackageVersion> Approve(string? editorId, DateTime? reviewedAtUtc = null)
    {
        if (!State.CanBeEvaluatedByEditor)
            return Result<ExperiencePackageVersion>.Failure(
                "Only a package version in PendingApproval status can be approved.");

        if (string.IsNullOrWhiteSpace(editorId))
            return Result<ExperiencePackageVersion>.Failure("Editor identifier is required.");

        if (editorId.Trim().Length > MaxEditorIdLength)
            return Result<ExperiencePackageVersion>.Failure(
                $"Editor identifier cannot exceed {MaxEditorIdLength} characters.");

        ReviewedByEditorId = editorId.Trim();
        ReviewedAtUtc = reviewedAtUtc ?? DateTime.UtcNow;
        OutcomeReason = null;
        TransitionTo(new ApprovedPackageVersionState());

        return Result<ExperiencePackageVersion>.Success(this);
    }

    public Result<ExperiencePackageVersion> Reject(string? editorId, string? reason, DateTime? reviewedAtUtc = null)
    {
        if (!State.CanBeEvaluatedByEditor)
            return Result<ExperiencePackageVersion>.Failure(
                "Only a package version in PendingApproval status can be rejected.");

        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(editorId))
            errors.Add("Editor identifier is required.");
        else if (editorId.Trim().Length > MaxEditorIdLength)
            errors.Add($"Editor identifier cannot exceed {MaxEditorIdLength} characters.");

        if (string.IsNullOrWhiteSpace(reason))
            errors.Add("A rejection reason is required.");
        else if (reason.Trim().Length > MaxOutcomeReasonLength)
            errors.Add($"Rejection reason cannot exceed {MaxOutcomeReasonLength} characters.");

        if (errors.Count > 0)
            return Result<ExperiencePackageVersion>.Failure(errors);

        ReviewedByEditorId = editorId!.Trim();
        ReviewedAtUtc = reviewedAtUtc ?? DateTime.UtcNow;
        OutcomeReason = reason!.Trim();
        TransitionTo(new RejectedPackageVersionState());

        return Result<ExperiencePackageVersion>.Success(this);
    }

    public Result<ExperiencePackageVersion> Archive()
    {
        if (Status != PackageVersionStatus.Approved)
            return Result<ExperiencePackageVersion>.Failure(
                "Only an Approved package version can be archived.");

        TransitionTo(new ArchivedPackageVersionState());
        return Result<ExperiencePackageVersion>.Success(this);
    }

    public Result<ExperiencePackageVersion> Withdraw()
    {
        if (!State.CanBeWithdrawnByOperator)
            return Result<ExperiencePackageVersion>.Failure(
                "This package version cannot be withdrawn in its current state.");

        TransitionTo(new WithdrawnPackageVersionState());
        return Result<ExperiencePackageVersion>.Success(this);
    }

    public void TransitionTo(IPackageVersionState newState)
    {
        _state = newState ?? throw new ArgumentNullException(nameof(newState));
        Status = newState.Status;
    }

    public void RestoreState()
    {
        _state = CreateState(Status);
    }

    public static List<string> ValidateVersionData(
        string? name,
        decimal? price,
        IReadOnlyList<ExperienceProposal> resolvedProposals,
        Guid itineraryId,
        Guid segmentId,
        string operatorId)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(name))
            errors.Add("Package name is required.");
        else if (name.Trim().Length > MaxNameLength)
            errors.Add($"Package name cannot exceed {MaxNameLength} characters.");

        if (resolvedProposals.Count < 2)
        {
            errors.Add("A package must include at least two distinct approved experiences.");
        }
        else if (resolvedProposals.Select(p => p.Id).Distinct().Count() != resolvedProposals.Count)
        {
            errors.Add("A package cannot contain duplicate experiences.");
        }

        foreach (var proposal in resolvedProposals)
        {
            if (proposal.ItineraryId != itineraryId || proposal.SegmentId != segmentId)
            {
                errors.Add("All included experiences must belong to the same segment of the itinerary.");
                break;
            }
        }

        if (resolvedProposals.Any(p => !string.Equals(p.OperatorId, operatorId, StringComparison.Ordinal)))
        {
            errors.Add("An operator can only include their own experiences in a package.");
        }

        if (resolvedProposals.Any(p => p.Status != ProposalStatus.Approved))
        {
            errors.Add("All included experiences must be in Approved status.");
        }

        if (resolvedProposals.Count >= 2)
        {
            var priceResult = ValidatePrice(price, resolvedProposals);
            if (priceResult.IsFailure)
                errors.AddRange(priceResult.Errors);
        }
        else
        {
            var basicPrice = ValidateBasicPrice(price);
            if (basicPrice.IsFailure)
                errors.AddRange(basicPrice.Errors);
        }

        return errors;
    }

    private static Result<decimal> ValidateBasicPrice(decimal? price)
    {
        if (!price.HasValue || price.Value <= 0m)
            return Result<decimal>.Failure("Package price must be a numeric value greater than zero in euros per person.");

        if (price.Value > MaxPrice || decimal.Round(price.Value, 2) != price.Value)
            return Result<decimal>.Failure($"Package price cannot exceed {MaxPrice.ToString("0.00", CultureInfo.InvariantCulture)} EUR or have more than two decimal places.");

        return Result<decimal>.Success(price.Value);
    }

    public static Result<decimal> ValidatePrice(decimal? price, IReadOnlyList<ExperienceProposal> includedProposals)
    {
        var sum = includedProposals.Sum(p => p.Price);
        if (sum <= 0.01m)
        {
            return Result<decimal>.Failure(
                $"The sum of the included experiences ({sum.ToString("0.00", CultureInfo.InvariantCulture)} EUR) does not allow a positive discounted package price.");
        }

        var maxAllowed = Math.Min(MaxPrice, sum - 0.01m);
        var maximum = $"Maximum price allowed is {maxAllowed.ToString("0.00", CultureInfo.InvariantCulture)} EUR.";
        var basic = ValidateBasicPrice(price);
        if (basic.IsFailure)
            return Result<decimal>.Failure($"{basic.Errors[0]} {maximum}");

        if (price!.Value >= sum)
        {
            return Result<decimal>.Failure(
                $"Package price must be lower than the sum of the included experiences ({sum.ToString("0.00", CultureInfo.InvariantCulture)} EUR). {maximum}");
        }

        return Result<decimal>.Success(price.Value);
    }

    private static IPackageVersionState CreateState(PackageVersionStatus status) => status switch
    {
        PackageVersionStatus.PendingApproval => new PendingApprovalPackageVersionState(),
        PackageVersionStatus.Approved => new ApprovedPackageVersionState(),
        PackageVersionStatus.Rejected => new RejectedPackageVersionState(),
        PackageVersionStatus.Archived => new ArchivedPackageVersionState(),
        PackageVersionStatus.Withdrawn => new WithdrawnPackageVersionState(),
        _ => new PendingApprovalPackageVersionState()
    };
}

