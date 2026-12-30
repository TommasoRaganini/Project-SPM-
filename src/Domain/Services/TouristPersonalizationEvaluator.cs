using Domain.Common;
using Domain.Entities;
using Domain.States;

namespace Domain.Services;

/// <summary>
/// Stateless domain service that evaluates a tourist's selection of individual experiences
/// and versioned experience packages on an itinerary (US09 AC04-AC06, US10 AC04-AC05).
/// </summary>
public static class TouristPersonalizationEvaluator
{
    public static Result<TouristSelectionEvaluation> EvaluateSelection(
        IReadOnlyCollection<ExperienceProposal> proposals,
        IReadOnlyCollection<ExperiencePackage> packages,
        IEnumerable<Guid> selectedExperienceIds,
        IEnumerable<Guid> selectedPackageIds) =>
        EvaluateSelection(
            proposals,
            packages,
            selectedExperienceIds,
            selectedPackageIds.Select(id => new TouristPackageSelection(id)));

    public static Result<TouristSelectionEvaluation> EvaluateSelection(
        IReadOnlyCollection<ExperienceProposal> proposals,
        IReadOnlyCollection<ExperiencePackage> packages,
        IEnumerable<Guid> selectedExperienceIds,
        IEnumerable<TouristPackageSelection> selectedPackages)
    {
        var experienceIds = selectedExperienceIds.Distinct().ToList();
        var packageSelections = selectedPackages
            .GroupBy(s => s.PackageId)
            .Select(g => g.First())
            .ToList();

        var proposalsById = proposals.ToDictionary(p => p.Id);
        var packagesById = packages.ToDictionary(p => p.Id);

        var errors = new List<string>();
        var totalCost = 0m;
        var validExperienceIds = new List<Guid>();
        var validPackageIds = new List<Guid>();
        var unavailablePackages = new List<UnavailablePackageSelection>();
        var selectedPackageEvaluations = new List<SelectedPackageEvaluation>();
        var autoRemovedExperiences = new List<AutoRemovedExperienceSelection>();
        var coveredByUnmodifiedPackages = new HashSet<Guid>();
        var coveredByModifiedPackages = new Dictionary<Guid, (Guid PackageId, string PackageName)>();

        foreach (var selection in packageSelections)
        {
            if (!packagesById.TryGetValue(selection.PackageId, out var package))
            {
                errors.Add($"Package '{selection.PackageId}' does not belong to this itinerary.");
                continue;
            }

            if (package.ActiveApprovedVersion == null)
            {
                if (package.IsWithdrawn)
                {
                    unavailablePackages.Add(new UnavailablePackageSelection(
                        package.Id,
                        package.LatestVersion.Name,
                        "The package has been withdrawn."));
                    continue;
                }

                errors.Add($"Package '{package.CurrentVersion.Name}' is not approved and cannot be selected.");
                continue;
            }

            var availability = package.EvaluateAvailability(proposals);
            if (!availability.IsSelectable)
            {
                unavailablePackages.Add(new UnavailablePackageSelection(
                    package.Id,
                    package.ActiveApprovedVersion.Name,
                    availability.UnavailableReason ?? "The package is currently unavailable."));
                continue;
            }

            var active = package.ActiveApprovedVersion;
            var isModified = false;
            int? previousVersionNumber = null;
            decimal? previousPrice = null;
            string? previousName = null;

            if (selection.SelectedVersionNumber.HasValue &&
                selection.SelectedVersionNumber.Value != active.VersionNumber)
            {
                var prev = package.Versions.FirstOrDefault(
                    v => v.VersionNumber == selection.SelectedVersionNumber.Value);

                if (prev == null || selection.SelectedVersionNumber.Value > active.VersionNumber)
                {
                    errors.Add($"Selected version {selection.SelectedVersionNumber.Value} does not exist for package '{active.Name}'.");
                    continue;
                }

                if (prev.Status != PackageVersionStatus.Archived)
                {
                    errors.Add($"Selected version {selection.SelectedVersionNumber.Value} of package '{active.Name}' was never an active approved version.");
                    continue;
                }

                isModified = true;
                previousVersionNumber = prev.VersionNumber;
                previousPrice = prev.Price;
                previousName = prev.Name;
            }

            var includedIds = active.Items.Select(i => i.ProposalId).OrderBy(id => id).ToList();
            validPackageIds.Add(package.Id);
            totalCost += active.Price;

            selectedPackageEvaluations.Add(new SelectedPackageEvaluation(
                package.Id,
                package.SegmentId,
                active.Name,
                active.Price,
                active.VersionNumber,
                isModified,
                previousVersionNumber,
                previousPrice,
                previousName,
                includedIds));

            foreach (var itemId in includedIds)
            {
                if (isModified)
                {
                    coveredByModifiedPackages.TryAdd(itemId, (package.Id, active.Name));
                }
                else
                {
                    coveredByUnmodifiedPackages.Add(itemId);
                }
            }
        }

        foreach (var experienceId in experienceIds)
        {
            if (!proposalsById.TryGetValue(experienceId, out var proposal))
            {
                errors.Add($"Experience '{experienceId}' does not belong to this itinerary.");
                continue;
            }

            if (!proposal.State.IsSelectableByTourist)
            {
                errors.Add($"Experience '{proposal.Title}' is not approved and cannot be selected.");
                continue;
            }

            if (coveredByUnmodifiedPackages.Contains(experienceId))
            {
                errors.Add($"Experience '{proposal.Title}' is already included in a selected package and cannot also be selected individually.");
                continue;
            }

            if (coveredByModifiedPackages.TryGetValue(experienceId, out var coveringPackage))
            {
                autoRemovedExperiences.Add(new AutoRemovedExperienceSelection(
                    proposal.Id,
                    proposal.Title,
                    coveringPackage.PackageId,
                    coveringPackage.PackageName));
                continue;
            }

            validExperienceIds.Add(experienceId);
            totalCost += proposal.Price;
        }

        if (errors.Count > 0)
            return Result<TouristSelectionEvaluation>.Failure(errors);

        return Result<TouristSelectionEvaluation>.Success(new TouristSelectionEvaluation(
            totalCost,
            validExperienceIds,
            validPackageIds,
            unavailablePackages,
            selectedPackageEvaluations,
            autoRemovedExperiences));
    }
}

