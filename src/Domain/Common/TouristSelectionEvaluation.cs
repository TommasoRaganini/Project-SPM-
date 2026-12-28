namespace Domain.Common;

public record UnavailablePackageSelection(
    Guid PackageId,
    string Name,
    string Reason);

public record TouristSelectionEvaluation(
    decimal TotalCost,
    IReadOnlyList<Guid> SelectedExperienceIds,
    IReadOnlyList<Guid> SelectedPackageIds,
    IReadOnlyList<UnavailablePackageSelection> UnavailablePackages);

