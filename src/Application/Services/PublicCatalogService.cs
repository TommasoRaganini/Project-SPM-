
using Application.DTOs.Requests;
using Application.DTOs.Responses;
using Application.Interfaces;
using Domain.Common;
using Domain.Entities;
using Domain.Services;
using Domain.States;

namespace Application.Services;

public class PublicCatalogService : IPublicCatalogService
{
    private readonly IItineraryRepository _itineraryRepository;
    private readonly IExperienceProposalRepository _proposalRepository;
    private readonly IExperiencePackageRepository _packageRepository;
    private readonly IExperienceRatingService? _ratingService;
    private readonly IExperienceRankingService? _rankingService;
    private readonly TimeProvider _clock;

    // Constructor used by existing tests that do not require ranking.
    public PublicCatalogService(
        IItineraryRepository itineraryRepository,
        IExperienceProposalRepository proposalRepository,
        IExperiencePackageRepository packageRepository)
        : this(
            itineraryRepository,
            proposalRepository,
            packageRepository,
            null,
            null,
            null)
    {
    }

    // Full constructor used by Dependency Injection.
    public PublicCatalogService(
        IItineraryRepository itineraryRepository,
        IExperienceProposalRepository proposalRepository,
        IExperiencePackageRepository packageRepository,
        IExperienceRatingService? ratingService,
        IExperienceRankingService? rankingService,
        TimeProvider? clock = null)
    {
        _itineraryRepository = itineraryRepository;
        _proposalRepository = proposalRepository;
        _packageRepository = packageRepository;
        _ratingService = ratingService;
        _rankingService = rankingService;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<PublicCatalogResponse> GetPublicCatalogAsync(
        CancellationToken cancellationToken = default)
    {
        var list = await _itineraryRepository.GetPublicCatalogAsync(cancellationToken);
        var items = list.Select(ItineraryResponse.FromEntity).ToList();

        var message = items.Count == 0
            ? "No published itineraries available at this time."
            : null;

        return new PublicCatalogResponse(items, message);
    }

    /// <summary>
    /// Retrieves a published itinerary with its ordered stops and selectable experiences.
    /// US14 AC05: only currently selectable experiences are returned.
    /// US14 AC06: each experience includes its position and rating summary.
    /// US14 AC07: the original repository order is preserved when ranking is disabled.
    /// </summary>
    public async Task<Result<PublicItineraryDetailResponse>> GetPublishedItineraryByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var itinerary = await _itineraryRepository.GetByIdAsync(id, cancellationToken);

        if (itinerary == null)
            return Result<PublicItineraryDetailResponse>.NotFound("Itinerary not found.");

        if (itinerary.Status != ItineraryStatus.Published)
            return Result<PublicItineraryDetailResponse>.NotFound("Itinerary is not published.");

        // US14 AC05: retrieve current proposals on every consultation,
        // so changes in proposal status are immediately reflected in the catalog.
        var proposals = await _proposalRepository.GetByItineraryAsync(id, cancellationToken);
        var packages = await _packageRepository.GetByItineraryAsync(id, cancellationToken);

        // US14 AC05: only proposals currently selectable by tourists are displayed.
        // Pending approval and withdrawn proposals are therefore excluded.
        var selectableProposals = proposals
            .Where(proposal => proposal.State.IsSelectableByTourist)
            .ToList();

        var experiences = new List<PublicExperienceResponse>();

        // Ranking is managed independently for each segment.
        foreach (var segmentGroup in selectableProposals.GroupBy(proposal => proposal.SegmentId))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var segment = itinerary.GetSegmentById(segmentGroup.Key);

            if (segment == null)
                continue;

            if (segment.IsRankingEnabled)
            {
                // US14 AC02, AC03, AC04: use the ranking service
                // to apply the score, rating-count, approval-date and title criteria.
                if (_rankingService == null)
                {
                    throw new InvalidOperationException(
                        "Experience ranking service is not configured.");
                }

                var rankingResult = await _rankingService.GetSegmentRankingAsync(
                    id,
                    segment.Id,
                    cancellationToken);

                if (rankingResult.IsFailure)
                {
                    return Result<PublicItineraryDetailResponse>.Failure(
                        rankingResult.ErrorType,
                        rankingResult.Errors);
                }

                var proposalsById = segmentGroup.ToDictionary(proposal => proposal.Id);

                foreach (var rankingItem in rankingResult.Value!)
                {
                    if (!proposalsById.TryGetValue(
                            rankingItem.ExperienceProposalId,
                            out var proposal))
                    {
                        continue;
                    }

                    // US14 AC06: return the ranking position,
                    // average score and total number of ratings for the experience.
                    experiences.Add(PublicExperienceResponse.FromEntity(
                        proposal,
                        rankingItem.Position,
                        rankingItem.AverageScore,
                        rankingItem.RatingCount));
                }
            }
            else
            {
                // US14 AC07: preserve repository order when ranking is disabled.
                if (_ratingService == null)
                {
                    throw new InvalidOperationException(
                        "Experience rating service is not configured.");
                }

                var position = 1;

                foreach (var proposal in segmentGroup)
                {
                    var summaryResult = await _ratingService.GetRatingSummaryAsync(
                        proposal.Id,
                        cancellationToken);

                    if (summaryResult.IsFailure)
                    {
                        return Result<PublicItineraryDetailResponse>.Failure(
                            summaryResult.ErrorType,
                            summaryResult.Errors);
                    }

                    var summary = summaryResult.Value!;

                    // US14 AC06: include position and rating summary
                    // even when the segment ranking is disabled.
                    experiences.Add(PublicExperienceResponse.FromEntity(
                        proposal,
                        position,
                        summary.AverageScore,
                        summary.RatingCount));

                    position++;
                }
            }
        }

        return Result<PublicItineraryDetailResponse>.Success(
            PublicItineraryDetailResponse.FromEntity(
                itinerary,
                experiences,
                proposals,
                packages));
    }

    public async Task<Result<TouristPersonalizationSummaryResponse>> EvaluatePersonalizationSummaryAsync(
        Guid itineraryId,
        EvaluatePersonalizationSummaryRequest? request,
        CancellationToken cancellationToken = default)
    {
        var itinerary = await _itineraryRepository.GetByIdAsync(
            itineraryId,
            cancellationToken);

        if (itinerary == null || !itinerary.State.IsVisibleInPublicCatalog)
            return Result<TouristPersonalizationSummaryResponse>.NotFound("Itinerary not found.");

        var experienceIds = request?.SelectedExperienceIds ?? Array.Empty<Guid>();
        var packageSelections = new List<TouristPackageSelection>();

        if (request?.SelectedPackages != null)
        {
            for (var index = 0; index < request.SelectedPackages.Count; index++)
            {
                var item = request.SelectedPackages[index];

                if (item == null || item.PackageId == Guid.Empty)
                    return Result<TouristPersonalizationSummaryResponse>.Failure(
                        $"selectedPackages[{index}]: A valid packageId is required.");

                // US10 AC04: Only the client knows which version the tourist originally selected.
                if (item.SelectedVersionNumber <= 0)
                    return Result<TouristPersonalizationSummaryResponse>.Failure(
                        $"selectedPackages[{index}]: Provide the selectedVersionNumber from the catalog when the package was selected.");

                packageSelections.Add(
                    new TouristPackageSelection(item.PackageId, item.SelectedVersionNumber));
            }
        }

        var proposals = await _proposalRepository.GetByItineraryAsync(
            itineraryId,
            cancellationToken);

        var packages = await _packageRepository.GetByItineraryAsync(
            itineraryId,
            cancellationToken);

        var evaluation = TouristPersonalizationEvaluator.EvaluateSelection(
            proposals,
            packages,
            experienceIds,
            packageSelections);

        if (evaluation.IsFailure)
            return Result<TouristPersonalizationSummaryResponse>.Failure(
                evaluation.ErrorType,
                evaluation.Errors);

        return EvaluateVisits(
            itinerary,
            proposals,
            packages,
            evaluation.Value!,
            packageSelections,
            request,
            _clock.GetUtcNow());
    }

    /// <summary>
    /// US12 AC04, AC07: Resolve visits against the current package versions without saving any dates.
    /// </summary>
    private static Result<TouristPersonalizationSummaryResponse> EvaluateVisits(
        Itinerary itinerary,
        IReadOnlyCollection<ExperienceProposal> proposals,
        IReadOnlyCollection<ExperiencePackage> packages,
        TouristSelectionEvaluation selection,
        IReadOnlyList<TouristPackageSelection> packageSelections,
        EvaluatePersonalizationSummaryRequest? request,
        DateTimeOffset now)
    {
        var proposalsById = proposals.ToDictionary(p => p.Id);

        var selectedIds = selection.SelectedExperienceIds
            .Concat(selection.SelectedPackages.SelectMany(p => p.IncludedProposalIds))
            .ToHashSet();

        var dates = new Dictionary<Guid, DateTimeOffset>();
        HashSet<Guid>? originalPackageItems = null;

        foreach (var item in request?.PlannedVisits ?? Array.Empty<PlannedVisitRequest?>())
        {
            if (item == null)
                return Result<TouristPersonalizationSummaryResponse>.Failure(
                    "A planned visit is required.");

            if (item.ExperienceId == Guid.Empty)
                return Result<TouristPersonalizationSummaryResponse>.Failure(
                    "Each planned visit must reference a selected experience.");

            if (!dates.TryAdd(item.ExperienceId, item.PlannedDateTime))
                return Result<TouristPersonalizationSummaryResponse>.Failure(
                    "Only one visit per experience can be planned.");

            if (!selectedIds.Contains(item.ExperienceId))
            {
                originalPackageItems ??= GetOriginalPackageItems(
                    packages,
                    packageSelections);

                if (!originalPackageItems.Contains(item.ExperienceId))
                    return Result<TouristPersonalizationSummaryResponse>.Failure(
                        "Each planned visit must reference a selected experience.");
            }
        }

        var experiences = new Dictionary<Guid, SelectedExperienceSummaryResponse>();

        foreach (var id in selectedIds)
        {
            var visit = PlannedVisit.Evaluate(
                proposalsById[id],
                dates.TryGetValue(id, out var date) ? date : null,
                now);

            if (visit.IsFailure)
                return Result<TouristPersonalizationSummaryResponse>.Failure(
                    $"Experience '{id}': {visit.Errors[0]}");

            experiences.Add(
                id,
                SelectedExperienceSummaryResponse.FromVisit(
                    proposalsById[id],
                    visit.Value!));
        }

        var warnings = EvaluateDeselections(
            request?.DeselectedVisits,
            proposalsById,
            selectedIds,
            dates,
            now);

        if (warnings.IsFailure)
            return Result<TouristPersonalizationSummaryResponse>.Failure(
                warnings.Errors);

        return Result<TouristPersonalizationSummaryResponse>.Success(
            TouristPersonalizationSummaryResponse.FromEvaluation(
                itinerary,
                selection,
                experiences,
                warnings.Value!));
    }

    /// <summary>
    /// US12 AC04: Only dates from the original, publicly selectable package version can become obsolete.
    /// </summary>
    private static HashSet<Guid> GetOriginalPackageItems(
        IReadOnlyCollection<ExperiencePackage> packages,
        IReadOnlyList<TouristPackageSelection> packageSelections)
    {
        var versions = packageSelections
            .DistinctBy(p => p.PackageId)
            .ToDictionary(p => p.PackageId, p => p.SelectedVersionNumber);

        var ids = new HashSet<Guid>();

        foreach (var package in packages)
        {
            if (!versions.TryGetValue(package.Id, out var number))
                continue;

            var version = package.Versions.SingleOrDefault(
                v => v.VersionNumber == number);

            if (version?.Status is PackageVersionStatus.Approved or PackageVersionStatus.Archived ||
                (version?.Status == PackageVersionStatus.Withdrawn && version.ReviewedAtUtc.HasValue))
            {
                ids.UnionWith(version.Items.Select(i => i.ProposalId));
            }
        }

        return ids;
    }

    /// <summary>
    /// US12 AC05: A withdrawn experience can still be removed from a previous selection.
    /// </summary>
    private static Result<IReadOnlyList<CancellationWarningResponse>> EvaluateDeselections(
        IReadOnlyList<PlannedVisitRequest?>? removed,
        IReadOnlyDictionary<Guid, ExperienceProposal> proposals,
        IReadOnlySet<Guid> selectedIds,
        IReadOnlyDictionary<Guid, DateTimeOffset> plannedDates,
        DateTimeOffset now)
    {
        var warnings = new List<CancellationWarningResponse>();
        var removedIds = new HashSet<Guid>();

        foreach (var item in removed ?? Array.Empty<PlannedVisitRequest?>())
        {
            if (item == null ||
                item.ExperienceId == Guid.Empty ||
                selectedIds.Contains(item.ExperienceId) ||
                plannedDates.ContainsKey(item.ExperienceId) ||
                !removedIds.Add(item.ExperienceId) ||
                !proposals.TryGetValue(item.ExperienceId, out var proposal))
            {
                return Result<IReadOnlyList<CancellationWarningResponse>>.Failure(
                    "Each deselected visit must reference a distinct experience on this itinerary outside the selection.");
            }

            if (PlannedVisit.HasExpired(proposal, item.PlannedDateTime, now))
            {
                warnings.Add(new CancellationWarningResponse(
                    item.ExperienceId,
                    SelectedExperienceSummaryResponse.ExpiredMessage));
            }
        }

        return Result<IReadOnlyList<CancellationWarningResponse>>.Success(warnings);
    }
}
