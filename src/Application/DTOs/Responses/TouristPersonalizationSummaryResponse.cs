using Domain.Common;
using Domain.Entities;

namespace Application.DTOs.Responses;

public record SelectedPackageSummaryResponse(
    Guid PackageId,
    Guid SegmentId,
    string Name,
    decimal Price,
    int CurrentVersionNumber,
    bool IsModified,
    int? PreviousVersionNumber,
    decimal? PreviousPrice,
    string? PreviousName,
    IReadOnlyList<SelectedExperienceSummaryResponse> IncludedExperiences);

public record UnavailablePackageSummaryResponse(
    Guid PackageId,
    string Name,
    string Reason);

public record AutoRemovedExperienceSummaryResponse(
    Guid ExperienceId,
    string Title,
    Guid CoveredByPackageId,
    string PackageName);

public record CancellationWarningResponse(Guid ExperienceId, string Message);

/// <summary>
/// US10 AC04, AC05; US12 AC01-AC07: Stateless tourist personalization summary including modified package tracking, cost calculation, planned visit cancellation status and expiry, and deselection warnings.
/// </summary>
public record TouristPersonalizationSummaryResponse(
    Guid ItineraryId,
    string Title,
    string Theme,
    string Description,
    IReadOnlyList<ItineraryStopResponse> FixedStops,
    IReadOnlyList<SelectedExperienceSummaryResponse> SelectedExperiences,
    IReadOnlyList<SelectedPackageSummaryResponse> SelectedPackages,
    IReadOnlyList<UnavailablePackageSummaryResponse> UnavailablePackages,
    IReadOnlyList<AutoRemovedExperienceSummaryResponse> AutoRemovedExperiences,
    decimal TotalCostPerPerson,
    string Currency,
    string CostQualification,
    IReadOnlyList<CancellationWarningResponse> CancellationWarnings)
{
    public static TouristPersonalizationSummaryResponse FromEvaluation(
        Itinerary itinerary,
        TouristSelectionEvaluation evaluation,
        IReadOnlyDictionary<Guid, SelectedExperienceSummaryResponse> experiences,
        IReadOnlyList<CancellationWarningResponse> warnings)
    {
        var fixedStops = itinerary.GetOrderedStops()
            .Select(stop => new ItineraryStopResponse
            {
                Id = stop.Id,
                ItineraryId = stop.ItineraryId,
                Name = stop.Name,
                Description = stop.Description,
                Latitude = stop.Latitude,
                Longitude = stop.Longitude,
                Position = stop.Position
            }).ToList();

        var selectedExperiences = evaluation.SelectedExperienceIds
            .Select(id => experiences[id])
            .ToList();

        var selectedPackages = evaluation.SelectedPackages
            .Select(pkg => new SelectedPackageSummaryResponse(
                pkg.PackageId,
                pkg.SegmentId,
                pkg.Name,
                pkg.Price,
                pkg.CurrentVersionNumber,
                pkg.IsModified,
                pkg.PreviousVersionNumber,
                pkg.PreviousPrice,
                pkg.PreviousName,
                pkg.IncludedProposalIds
                    .Select(id => experiences[id])
                    .ToList()))
            .ToList();

        var unavailablePackages = evaluation.UnavailablePackages
            .Select(u => new UnavailablePackageSummaryResponse(u.PackageId, u.Name, u.Reason))
            .ToList();

        var autoRemovedExperiences = evaluation.AutoRemovedExperiences
            .Select(a => new AutoRemovedExperienceSummaryResponse(
                a.ExperienceId, a.Title, a.CoveredByPackageId, a.PackageName))
            .ToList();

        return new TouristPersonalizationSummaryResponse(
            itinerary.Id,
            itinerary.Title,
            itinerary.Theme,
            itinerary.Description,
            fixedStops,
            selectedExperiences,
            selectedPackages,
            unavailablePackages,
            autoRemovedExperiences,
            evaluation.TotalCost,
            "EUR",
            "Cost of the selected optional experiences and packages per person. No booking or payment is performed.",
            warnings);
    }
}
