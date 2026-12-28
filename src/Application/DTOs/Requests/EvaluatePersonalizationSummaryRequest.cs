namespace Application.DTOs.Requests;

public record SelectedPackageItemRequest(
    Guid PackageId,
    int? SelectedVersionNumber = null);

public record EvaluatePersonalizationSummaryRequest(
    IReadOnlyList<Guid>? SelectedExperienceIds = null,
    IReadOnlyList<SelectedPackageItemRequest>? SelectedPackages = null);

