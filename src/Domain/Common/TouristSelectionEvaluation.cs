namespace Domain.Common;

public record TouristPackageSelection(
    Guid PackageId,
    int? SelectedVersionNumber = null);

public record SelectedPackageEvaluation(
    Guid PackageId,
    Guid SegmentId,
    string Name,
    decimal Price,
    int CurrentVersionNumber,
    bool IsModified,
    int? PreviousVersionNumber,
    decimal? PreviousPrice,
    string? PreviousName,
    IReadOnlyList<Guid> IncludedProposalIds);

public record AutoRemovedExperienceSelection(
    Guid ExperienceId,
    string Title,
    Guid CoveredByPackageId,
    string PackageName);

public record UnavailablePackageSelection(
    Guid PackageId,
    string Name,
    string Reason);

public record TouristSelectionEvaluation(
    decimal TotalCost,
    IReadOnlyList<Guid> SelectedExperienceIds,
    IReadOnlyList<Guid> SelectedPackageIds,
    IReadOnlyList<UnavailablePackageSelection> UnavailablePackages,
    IReadOnlyList<SelectedPackageEvaluation> SelectedPackages,
    IReadOnlyList<AutoRemovedExperienceSelection> AutoRemovedExperiences);

