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
    IReadOnlyList<PublicExperienceResponse> IncludedExperiences);

public record UnavailablePackageSummaryResponse(
    Guid PackageId,
    string Name,
    string Reason);

public record AutoRemovedExperienceSummaryResponse(
    Guid ExperienceId,
    string Title,
    Guid CoveredByPackageId,
    string PackageName);

/// <summary>
/// US10 AC04, AC05: Stateless tourist personalization summary including modified package tracking and cost calculation.
/// </summary>
public record TouristPersonalizationSummaryResponse(
    Guid ItineraryId,
    string Title,
    string Theme,
    string Description,
    IReadOnlyList<ItineraryStopResponse> FixedStops,
    IReadOnlyList<PublicExperienceResponse> SelectedExperiences,
    IReadOnlyList<SelectedPackageSummaryResponse> SelectedPackages,
    IReadOnlyList<UnavailablePackageSummaryResponse> UnavailablePackages,
    IReadOnlyList<AutoRemovedExperienceSummaryResponse> AutoRemovedExperiences,
    decimal TotalCostPerPerson,
    string Currency,
    string CostQualification)
{
    public static TouristPersonalizationSummaryResponse FromEvaluation(
        Itinerary itinerary,
        TouristSelectionEvaluation evaluation)
    {
        var proposalsById = itinerary.Proposals.ToDictionary(p => p.Id);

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
            .Select(id => proposalsById.TryGetValue(id, out var proposal) ? proposal : null)
            .Where(p => p != null)
            .Select(p => PublicExperienceResponse.FromEntity(p!))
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
                    .Select(id => proposalsById.TryGetValue(id, out var proposal) ? proposal : null)
                    .Where(p => p != null)
                    .Select(p => PublicExperienceResponse.FromEntity(p!))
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
            "Cost of the selected optional experiences and packages per person. No booking or payment is performed.");
    }
}

