namespace Application.DTOs.Requests;

public record SelectedPackageItemRequest(
    Guid PackageId,
    int SelectedVersionNumber);

public record EvaluatePersonalizationSummaryRequest(
    IReadOnlyList<Guid>? SelectedExperienceIds = null,
    IReadOnlyList<SelectedPackageItemRequest?>? SelectedPackages = null,
    IReadOnlyList<PlannedVisitRequest?>? PlannedVisits = null,
    IReadOnlyList<PlannedVisitRequest?>? DeselectedVisits = null);
