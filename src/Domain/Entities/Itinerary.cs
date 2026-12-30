using Domain.Common;
using Domain.States;

namespace Domain.Entities;

public class Itinerary
{
    public Guid Id { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string Theme { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public string GeographicalArea { get; private set; } = string.Empty;
    public string ResponsibleEditorId { get; private set; } = string.Empty;
    public DateTime CreatedAtUtc { get; private set; }
    public ItineraryStatus Status { get; private set; }
    public ParticipationStatus ParticipationStatus { get; private set; } = ParticipationStatus.Closed;

    private IItineraryState _state = null!;
    public IItineraryState State => _state ??= CreateState(Status);

    private IParticipationState _participationState = null!;
    public IParticipationState ParticipationState => _participationState ??= CreateParticipationState(ParticipationStatus);

    // Collection of fixed stops belonging to the itinerary
    private readonly List<ItineraryStop> _stops = new();
    public IReadOnlyCollection<ItineraryStop> Stops => _stops.AsReadOnly();

    // Collection of consecutive segments connecting the ordered stops
    private readonly List<ItinerarySegment> _segments = new();
    public IReadOnlyCollection<ItinerarySegment> Segments => _segments.AsReadOnly();

    // Audit trail of participation status transitions (US06 AC06)
    private readonly List<ItineraryParticipationHistoryEntry> _participationHistory = new();
    public IReadOnlyCollection<ItineraryParticipationHistoryEntry> ParticipationHistory => _participationHistory.AsReadOnly();

    // Experience proposals submitted by economic operators for this itinerary's segments
    private readonly List<ExperienceProposal> _proposals = new();
    public IReadOnlyCollection<ExperienceProposal> Proposals => _proposals.AsReadOnly();

    // Experience packages grouping two or more approved proposals on the same segment (US09, US10)
    private readonly List<ExperiencePackage> _packages = new();
    public IReadOnlyCollection<ExperiencePackage> Packages => _packages.AsReadOnly();

    // Private constructor for EF Core materialization
    private Itinerary()
    {
    }

    /// <summary>
    /// Creates a new thematic itinerary in draft status.
    /// </summary>
    public static Result<Itinerary> CreateDraft(
        string? title,
        string? theme,
        string? description,
        string? geographicalArea,
        string? responsibleEditorId)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(title))
            errors.Add("Title is required.");

        if (string.IsNullOrWhiteSpace(theme))
            errors.Add("Theme is required.");

        if (string.IsNullOrWhiteSpace(description))
            errors.Add("Description is required.");

        if (string.IsNullOrWhiteSpace(geographicalArea))
            errors.Add("Geographical area is required.");

        if (string.IsNullOrWhiteSpace(responsibleEditorId))
            errors.Add("Responsible editor is required.");

        if (errors.Count > 0)
            return Result<Itinerary>.Failure(errors);

        var itinerary = new Itinerary
        {
            Id = Guid.NewGuid(),
            Title = title!.Trim(),
            Theme = theme!.Trim(),
            Description = description!.Trim(),
            GeographicalArea = geographicalArea!.Trim(),
            ResponsibleEditorId = responsibleEditorId!.Trim(),
            CreatedAtUtc = DateTime.UtcNow
        };

        itinerary.TransitionTo(new DraftState());
        itinerary.TransitionParticipationTo(new ClosedParticipationState());

        return Result<Itinerary>.Success(itinerary);
    }

    /// <summary>
    /// Adds a new fixed stop to the itinerary and recalculates route segments.
    /// Only draft itineraries can be modified (governed by the State pattern).
    /// </summary>
    public Result<ItineraryStop> AddStop(
        string? name,
        string? description,
        double latitude,
        double longitude)
    {
        if (!State.CanEditStops)
            return Result<ItineraryStop>.Failure(
                "Only draft itineraries can be modified.");

        var result = ItineraryStop.Create(
            name,
            description,
            latitude,
            longitude);

        if (result.IsFailure)
            return result;

        result.Value!.SetItineraryId(Id);
        result.Value.SetPosition(_stops.Count + 1);

        _stops.Add(result.Value);
        RecalculateSegments();

        return Result<ItineraryStop>.Success(result.Value);
    }

    /// <summary>
    /// Updates an existing stop belonging to this itinerary.
    /// Only draft itineraries can be modified (governed by the State pattern).
    /// </summary>
    public Result<ItineraryStop> UpdateStop(
        Guid stopId,
        string? name,
        string? description,
        double latitude,
        double longitude)
    {
        if (!State.CanEditStops)
            return Result<ItineraryStop>.Failure(
                "Only draft itineraries can be modified.");

        var stop = _stops.FirstOrDefault(s => s.Id == stopId);

        if (stop == null)
            return Result<ItineraryStop>.Failure("Stop not found.");

        return stop.Update(
            name,
            description,
            latitude,
            longitude);
    }

    public IEnumerable<ItineraryStop> GetOrderedStops() =>
        _stops.OrderBy(stop => stop.Position).ThenBy(stop => stop.Id);

    public IEnumerable<ItinerarySegment> GetOrderedSegments() =>
        _segments.OrderBy(segment => segment.Position).ThenBy(segment => segment.Id);

    public ItinerarySegment? GetSegmentById(Guid segmentId) =>
        _segments.FirstOrDefault(segment => segment.Id == segmentId);

    public ItinerarySegment? GetSegmentByStops(Guid fromStopId, Guid toStopId) =>
        _segments.FirstOrDefault(segment => segment.FromStopId == fromStopId && segment.ToStopId == toStopId);

    public IEnumerable<ItineraryParticipationHistoryEntry> GetParticipationHistory() =>
        _participationHistory.OrderBy(entry => entry.ChangedAtUtc).ThenBy(entry => entry.Id);

    public IEnumerable<ExperienceProposal> GetProposalsForSegment(Guid segmentId) =>
        _proposals
            .Where(proposal => proposal.SegmentId == segmentId)
            .OrderBy(proposal => proposal.CreatedAtUtc)
            .ThenBy(proposal => proposal.Id);

    /// <summary>
    /// Publishes a draft itinerary once prerequisites (title, theme, description, and at least two fixed stops) are met.
    /// Participation remains closed until explicitly opened.
    /// </summary>
    public Result<Itinerary> Publish()
    {
        var errors = new List<string>();

        if (Status != ItineraryStatus.Draft)
            errors.Add("Only draft itineraries can be published.");

        if (string.IsNullOrWhiteSpace(Title))
            errors.Add("Title is required.");

        if (string.IsNullOrWhiteSpace(Theme))
            errors.Add("Theme is required.");

        if (string.IsNullOrWhiteSpace(Description))
            errors.Add("Description is required.");

        if (_stops.Count < 2)
            errors.Add("An itinerary must have at least two fixed stops to be published.");

        if (errors.Count > 0)
            return Result<Itinerary>.Failure(errors);

        RecalculateSegments();
        TransitionTo(new PublishedState());
        TransitionParticipationTo(new ClosedParticipationState());

        return Result<Itinerary>.Success(this);
    }

    /// <summary>
    /// Replaces the order of all fixed stops in a draft itinerary and recalculates consecutive segments.
    /// Validates that every existing stop is specified exactly once.
    /// </summary>
    public Result<IReadOnlyList<ItineraryStop>> ReorderStops(IReadOnlyList<Guid> stopIds)
    {
        if (!State.CanEditStops)
            return Result<IReadOnlyList<ItineraryStop>>.Failure(
                "Only draft itineraries can be modified.");

        var stopsById = _stops.ToDictionary(stop => stop.Id);
        if (stopIds.Count != stopsById.Count ||
            stopIds.Distinct().Count() != stopIds.Count ||
            stopIds.Any(id => !stopsById.ContainsKey(id)))
        {
            return Result<IReadOnlyList<ItineraryStop>>.Failure(
                "Specify every itinerary stop exactly once.");
        }

        var orderedStops = stopIds.Select(id => stopsById[id]).ToList();
        for (var index = 0; index < orderedStops.Count; index++)
            orderedStops[index].SetPosition(index + 1);

        RecalculateSegments();

        return Result<IReadOnlyList<ItineraryStop>>.Success(orderedStops);
    }

    /// <summary>
    /// Opens a published itinerary to participation by economic operators (US06 AC01, AC04, AC05, AC06).
    /// </summary>
    public Result<ItineraryParticipationHistoryEntry> OpenParticipation(
        string? editorId,
        DateTime? changedAtUtc = null) =>
        ApplyParticipationTransition(
            editorId,
            state => state.Open(),
            changedAtUtc);

    /// <summary>
    /// Closes a published itinerary to new operator proposals while preserving its published status (US06 AC03, AC04, AC05, AC06).
    /// </summary>
    public Result<ItineraryParticipationHistoryEntry> CloseParticipation(
        string? editorId,
        DateTime? changedAtUtc = null) =>
        ApplyParticipationTransition(
            editorId,
            state => state.Close(),
            changedAtUtc);

    /// <summary>
    /// Validates whether an economic operator can submit a new proposal targeting the specified segment (US06 AC02, AC03).
    /// </summary>
    public Result<ItinerarySegment> ValidateProposalSubmission(Guid segmentId)
    {
        if (Status != ItineraryStatus.Published)
        {
            return Result<ItinerarySegment>.Failure(
                "Proposals can only be submitted for published itineraries.");
        }

        var participationValidation = ParticipationState.ValidateProposalSubmission();
        if (participationValidation.IsFailure)
        {
            return Result<ItinerarySegment>.Failure(participationValidation.Errors);
        }

        var segment = GetSegmentById(segmentId);
        if (segment == null)
        {
            return Result<ItinerarySegment>.Failure(
                "The specified segment does not belong to this itinerary.");
        }

        return Result<ItinerarySegment>.Success(segment);
    }

    /// <summary>
    /// Submits a new experience proposal associated with an existing segment of this itinerary when participation is Open.
    /// Rejects submission with an explanatory message when participation is Closed (US06 AC02, AC03; foundation for US07/US08).
    /// </summary>
    public Result<ExperienceProposal> SubmitProposal(
        Guid segmentId,
        string? operatorId,
        string? title,
        string? description,
        double latitude,
        double longitude,
        ExperiencePricingType? pricingType = ExperiencePricingType.Free,
        decimal? price = null,
        int? durationMinutes = null,
        Guid? sourceProposalId = null,
        DateTime? copiedAtUtc = null,
        DateTime? createdAtUtc = null,
        IReadOnlyList<ExperienceTimeSlot>? timeSlots = null,
        int? cancellationDeadlineHours = null)
    {
        var targetCheck = ValidateProposalSubmission(segmentId);
        if (targetCheck.IsFailure)
        {
            return Result<ExperienceProposal>.Failure(targetCheck.Errors);
        }

        var proposalResult = ExperienceProposal.Create(
            Id,
            segmentId,
            operatorId,
            title,
            description,
            latitude,
            longitude,
            pricingType,
            price,
            durationMinutes,
            sourceProposalId,
            copiedAtUtc,
            createdAtUtc,
            timeSlots,
            cancellationDeadlineHours);

        if (proposalResult.IsFailure)
        {
            return proposalResult;
        }

        _proposals.Add(proposalResult.Value!);
        return proposalResult;
    }

    /// <summary>
    /// Creates a new experience package grouping two or more of the operator's approved proposals
    /// on the same segment (US09 AC01-AC03, AC07).
    /// </summary>
    public Result<ExperiencePackage> CreatePackage(
        Guid segmentId,
        string? operatorId,
        string? name,
        decimal? price,
        IReadOnlyList<Guid>? proposalIds,
        DateTime? createdAtUtc = null)
    {
        if (string.IsNullOrWhiteSpace(operatorId))
            return Result<ExperiencePackage>.Failure(
                "Authentication as an economic operator is required.");

        var targetCheck = ValidateProposalSubmission(segmentId);
        if (targetCheck.IsFailure)
            return Result<ExperiencePackage>.Failure(targetCheck.Errors);

        var resolvedResult = ResolveProposalsForPackage(proposalIds, segmentId, operatorId.Trim());
        if (resolvedResult.IsFailure)
            return Result<ExperiencePackage>.Failure(resolvedResult.Errors);

        var packageResult = ExperiencePackage.Create(
            Id,
            segmentId,
            operatorId.Trim(),
            name,
            price,
            resolvedResult.Value!,
            createdAtUtc);

        if (packageResult.IsFailure)
            return packageResult;

        _packages.Add(packageResult.Value!);
        return packageResult;
    }

    /// <summary>
    /// Updates an existing PendingApproval package in place (US09 AC07).
    /// Requires the itinerary to remain Open to participation.
    /// </summary>
    public Result<ExperiencePackage> UpdatePendingPackage(
        Guid packageId,
        string? operatorId,
        string? name,
        decimal? price,
        IReadOnlyList<Guid>? proposalIds)
    {
        if (string.IsNullOrWhiteSpace(operatorId))
            return Result<ExperiencePackage>.Failure(
                "Authentication as an economic operator is required.");

        var package = _packages.FirstOrDefault(p => p.Id == packageId);
        if (package == null)
            return Result<ExperiencePackage>.Failure("Package not found.");

        if (!string.Equals(package.OperatorId, operatorId.Trim(), StringComparison.Ordinal))
            return Result<ExperiencePackage>.Failure("Only the owning operator can modify this package.");

        var targetCheck = ValidateProposalSubmission(package.SegmentId);
        if (targetCheck.IsFailure)
            return Result<ExperiencePackage>.Failure(targetCheck.Errors);

        var resolvedResult = ResolveProposalsForPackage(proposalIds, package.SegmentId, operatorId.Trim());
        if (resolvedResult.IsFailure)
            return Result<ExperiencePackage>.Failure(resolvedResult.Errors);

        var updateResult = package.UpdatePendingVersion(name, price, resolvedResult.Value!);
        if (updateResult.IsFailure)
            return Result<ExperiencePackage>.Failure(updateResult.Errors);

        return Result<ExperiencePackage>.Success(package);
    }

    /// <summary>
    /// Creates a new PendingApproval version to modify an already Approved package (US10 AC01, AC02, AC06, AC08).
    /// Requires the itinerary to remain Open to participation.
    /// </summary>
    public Result<ExperiencePackage> RequestPackageModification(
        Guid packageId,
        string? operatorId,
        string? name,
        decimal? price,
        IReadOnlyList<Guid>? proposalIds,
        DateTime? createdAtUtc = null)
    {
        if (string.IsNullOrWhiteSpace(operatorId))
            return Result<ExperiencePackage>.Failure(
                "Authentication as an economic operator is required.");

        var package = _packages.FirstOrDefault(p => p.Id == packageId);
        if (package == null)
            return Result<ExperiencePackage>.Failure("Package not found.");

        if (!string.Equals(package.OperatorId, operatorId.Trim(), StringComparison.Ordinal))
            return Result<ExperiencePackage>.Failure("Only the owning operator can modify this package.");

        var targetCheck = ValidateProposalSubmission(package.SegmentId);
        if (targetCheck.IsFailure)
            return Result<ExperiencePackage>.Failure(targetCheck.Errors);

        IReadOnlyList<ExperienceProposal>? resolvedProposals = null;
        if (proposalIds != null)
        {
            var resolvedResult = ResolveProposalsForPackage(proposalIds, package.SegmentId, operatorId.Trim());
            if (resolvedResult.IsFailure)
                return Result<ExperiencePackage>.Failure(resolvedResult.Errors);
            resolvedProposals = resolvedResult.Value!;
        }

        var modificationResult = package.RequestModification(
            name,
            price,
            resolvedProposals,
            _proposals,
            createdAtUtc);

        if (modificationResult.IsFailure)
            return Result<ExperiencePackage>.Failure(modificationResult.Errors);

        return Result<ExperiencePackage>.Success(package);
    }

    /// <summary>
    /// Validates editor authorization and package version eligibility for approval (US10 AC03, AC07, AC08).
    /// Allowed even when participation is Closed.
    /// </summary>
    public Result<(ExperiencePackage Package, ExperiencePackageVersion PendingVersion, ExperiencePackageVersion? PreviousApprovedVersion)>
        ValidatePackageVersionApproval(
            Guid packageId,
            Guid versionId,
            string? editorId)
    {
        if (string.IsNullOrWhiteSpace(editorId) ||
            !string.Equals(ResponsibleEditorId, editorId.Trim(), StringComparison.Ordinal))
        {
            return Result<(ExperiencePackage, ExperiencePackageVersion, ExperiencePackageVersion?)>.Failure(
                "You are not authorized to moderate packages for this itinerary.");
        }

        var package = _packages.FirstOrDefault(p => p.Id == packageId);
        if (package == null)
            return Result<(ExperiencePackage, ExperiencePackageVersion, ExperiencePackageVersion?)>.Failure(
                "Package not found.");

        var validation = package.ValidatePendingVersionForApproval(versionId, editorId.Trim(), _proposals);
        if (validation.IsFailure)
            return Result<(ExperiencePackage, ExperiencePackageVersion, ExperiencePackageVersion?)>.Failure(validation.Errors);

        return Result<(ExperiencePackage, ExperiencePackageVersion, ExperiencePackageVersion?)>.Success(
            (package, validation.Value.PendingVersion, validation.Value.PreviousApprovedVersion));
    }

    /// <summary>
    /// Approves a PendingApproval package version as the responsible editor (US10 AC03, AC07, AC08).
    /// </summary>
    public Result<ExperiencePackage> ApprovePackageVersion(
        Guid packageId,
        Guid versionId,
        string? editorId,
        DateTime? reviewedAtUtc = null)
    {
        if (string.IsNullOrWhiteSpace(editorId) ||
            !string.Equals(ResponsibleEditorId, editorId.Trim(), StringComparison.Ordinal))
        {
            return Result<ExperiencePackage>.Failure(
                "You are not authorized to moderate packages for this itinerary.");
        }

        var package = _packages.FirstOrDefault(p => p.Id == packageId);
        if (package == null)
            return Result<ExperiencePackage>.Failure("Package not found.");

        var approveResult = package.ApproveVersion(versionId, editorId.Trim(), _proposals, reviewedAtUtc);
        if (approveResult.IsFailure)
            return Result<ExperiencePackage>.Failure(approveResult.Errors);

        return Result<ExperiencePackage>.Success(package);
    }

    /// <summary>
    /// Rejects a PendingApproval package version as the responsible editor (US10 AC03, AC08).
    /// </summary>
    public Result<ExperiencePackage> RejectPackageVersion(
        Guid packageId,
        Guid versionId,
        string? editorId,
        string? reason,
        DateTime? reviewedAtUtc = null)
    {
        if (string.IsNullOrWhiteSpace(editorId) ||
            !string.Equals(ResponsibleEditorId, editorId.Trim(), StringComparison.Ordinal))
        {
            return Result<ExperiencePackage>.Failure(
                "You are not authorized to moderate packages for this itinerary.");
        }

        var package = _packages.FirstOrDefault(p => p.Id == packageId);
        if (package == null)
            return Result<ExperiencePackage>.Failure("Package not found.");

        var rejectResult = package.RejectVersion(versionId, editorId.Trim(), reason, reviewedAtUtc);
        if (rejectResult.IsFailure)
            return Result<ExperiencePackage>.Failure(rejectResult.Errors);

        return Result<ExperiencePackage>.Success(package);
    }

    /// <summary>
    /// Withdraws a proposal owned by the operator and flags affected approved packages as requiring update (US10 AC07).
    /// </summary>
    public Result<ExperienceProposal> WithdrawProposal(
        Guid proposalId,
        string? operatorId)
    {
        var proposal = _proposals.FirstOrDefault(p => p.Id == proposalId);
        if (proposal == null)
            return Result<ExperienceProposal>.Failure("Proposal not found.");

        if (string.IsNullOrWhiteSpace(operatorId) ||
            !string.Equals(proposal.OperatorId, operatorId.Trim(), StringComparison.Ordinal))
        {
            return Result<ExperienceProposal>.Failure("Only the proposal owner can withdraw it.");
        }

        var wasApproved = proposal.Status == ProposalStatus.Approved;
        var withdrawResult = proposal.Withdraw();
        if (withdrawResult.IsFailure)
            return withdrawResult;

        if (wasApproved)
        {
            MarkPackagesRequiringUpdateForProposal(
                proposal.Id,
                $"Included experience '{proposal.Title}' was withdrawn. Update the package to make it selectable again.");
        }

        return Result<ExperienceProposal>.Success(proposal);
    }

    /// <summary>
    /// US11 AC01-AC04, AC07: Updates or clears the cancellation deadline of a proposal owned by the operator
    /// without altering its approval state or package selectability.
    /// </summary>
    public Result<ExperienceProposal> UpdateProposalCancellationDeadline(
        Guid proposalId,
        string? operatorId,
        int? cancellationDeadlineHours)
    {
        if (string.IsNullOrWhiteSpace(operatorId))
            return Result<ExperienceProposal>.Failure("Authenticated operator is required.");

        var proposal = _proposals.FirstOrDefault(p => p.Id == proposalId);
        if (proposal == null)
            return Result<ExperienceProposal>.Failure("Proposal not found.");

        if (!string.Equals(proposal.OperatorId, operatorId.Trim(), StringComparison.Ordinal))
            return Result<ExperienceProposal>.Failure("Only the proposal owner can change its cancellation deadline.");

        return proposal.UpdateCancellationDeadline(cancellationDeadlineHours);
    }

    /// <summary>
    /// Soft-deletes (withdraws) a package owned by the operator.
    /// Allowed even when participation is Closed (US09 AC07).
    /// </summary>
    public Result<ExperiencePackage> WithdrawPackage(
        Guid packageId,
        string? operatorId,
        DateTime? withdrawnAtUtc = null)
    {
        if (string.IsNullOrWhiteSpace(operatorId))
            return Result<ExperiencePackage>.Failure(
                "Authentication as an economic operator is required.");

        var package = _packages.FirstOrDefault(p => p.Id == packageId);
        if (package == null)
            return Result<ExperiencePackage>.Failure("Package not found.");

        return package.Withdraw(operatorId.Trim(), withdrawnAtUtc);
    }

    public IReadOnlyList<ExperiencePackage> GetSelectablePackages() =>
        _packages
            .Where(package => package.EvaluateAvailability(_proposals).IsSelectable)
            .OrderBy(package => package.CreatedAtUtc)
            .ThenBy(package => package.Id)
            .ToList();

    public IReadOnlyList<ExperiencePackage> GetPackagesForOperator(string operatorId) =>
        _packages
            .Where(package => string.Equals(package.OperatorId, operatorId.Trim(), StringComparison.Ordinal))
            .OrderBy(package => package.CreatedAtUtc)
            .ThenBy(package => package.Id)
            .ToList();

    /// <summary>
    /// Flags all approved packages that include the specified proposal as requiring an update
    /// until the package itself is updated and re-approved (US09 AC06, US10 AC07).
    /// </summary>
    public int MarkPackagesRequiringUpdateForProposal(Guid proposalId, string reason, DateTime? sinceUtc = null)
    {
        var count = 0;
        foreach (var package in _packages)
        {
            if (package.ContainsExperience(proposalId))
            {
                package.MarkRequiresUpdate(reason, sinceUtc);
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// Evaluates a tourist's selection of individual experiences and packages (US09 AC04, AC05, AC06).
    /// Enforces mutual exclusion between selected packages and their included experiences, counts each
    /// package price once, and flags previously selected packages that have become unavailable.
    /// </summary>
    public Result<TouristSelectionEvaluation> EvaluateTouristSelection(
        IEnumerable<Guid> selectedExperienceIds,
        IEnumerable<Guid> selectedPackageIds) =>
        EvaluateTouristSelection(
            selectedExperienceIds,
            selectedPackageIds.Select(id => new TouristPackageSelection(id)));

    /// <summary>
    /// Evaluates a tourist's selection including selected package versions (US09 AC04-AC06, US10 AC04-AC05).
    /// Migrates selections from archived versions to the active Approved version, flags them as modified
    /// with previous/new price, uses the new price in the total cost, and auto-removes individually selected
    /// experiences that were absorbed into a modified package.
    /// </summary>
    public Result<TouristSelectionEvaluation> EvaluateTouristSelection(
        IEnumerable<Guid> selectedExperienceIds,
        IEnumerable<TouristPackageSelection> selectedPackages)
    {
        var experienceIds = selectedExperienceIds.Distinct().ToList();
        var packageSelections = selectedPackages
            .GroupBy(s => s.PackageId)
            .Select(g => g.First())
            .ToList();

        var proposalsById = _proposals.ToDictionary(p => p.Id);
        var packagesById = _packages.ToDictionary(p => p.Id);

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

            var availability = package.EvaluateAvailability(_proposals);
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

    private Result<IReadOnlyList<ExperienceProposal>> ResolveProposalsForPackage(
        IReadOnlyList<Guid>? proposalIds,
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
        var proposalsById = _proposals.ToDictionary(p => p.Id);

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
            return Result<IReadOnlyList<ExperienceProposal>>.Failure(
                "An operator can only include their own experiences in a package.");

        if (resolved.Any(p => p.SegmentId != segmentId))
            return Result<IReadOnlyList<ExperienceProposal>>.Failure(
                "All included experiences must belong to the same segment of the itinerary.");

        if (resolved.Any(p => p.Status != ProposalStatus.Approved))
            return Result<IReadOnlyList<ExperienceProposal>>.Failure(
                "All included experiences must be in Approved status.");

        return Result<IReadOnlyList<ExperienceProposal>>.Success(resolved);
    }

    public void TransitionTo(IItineraryState newState)
    {
        _state = newState ?? throw new ArgumentNullException(nameof(newState));
        Status = newState.Status;
    }

    public void TransitionParticipationTo(IParticipationState newState)
    {
        _participationState = newState ?? throw new ArgumentNullException(nameof(newState));
        ParticipationStatus = newState.Status;
    }

    public void RestoreState()
    {
        _state = CreateState(Status);
        _participationState = CreateParticipationState(ParticipationStatus);
        foreach (var proposal in _proposals)
        {
            proposal.RestoreState();
        }
        foreach (var package in _packages)
        {
            package.RestoreState();
        }
    }

    private Result<ItineraryParticipationHistoryEntry> ApplyParticipationTransition(
        string? editorId,
        Func<IParticipationState, Result<IParticipationState>> transition,
        DateTime? changedAtUtc)
    {
        if (string.IsNullOrWhiteSpace(editorId) ||
            !string.Equals(ResponsibleEditorId, editorId.Trim(), StringComparison.Ordinal))
        {
            return Result<ItineraryParticipationHistoryEntry>.Failure(
                "You are not authorized to modify participation for this itinerary.");
        }

        if (!State.CanManageParticipation)
        {
            return Result<ItineraryParticipationHistoryEntry>.Failure(
                "Participation can only be managed for published itineraries.");
        }

        var previousStatus = ParticipationStatus;
        var transitionResult = transition(ParticipationState);
        if (transitionResult.IsFailure)
        {
            return Result<ItineraryParticipationHistoryEntry>.Failure(transitionResult.Errors);
        }

        TransitionParticipationTo(transitionResult.Value!);

        var historyResult = ItineraryParticipationHistoryEntry.Create(
            Id,
            previousStatus,
            ParticipationStatus,
            editorId.Trim(),
            changedAtUtc ?? DateTime.UtcNow);

        if (historyResult.IsFailure)
        {
            return historyResult;
        }

        _participationHistory.Add(historyResult.Value!);
        return historyResult;
    }

    private void RecalculateSegments()
    {
        var orderedStops = GetOrderedStops().ToList();
        if (orderedStops.Count < 2)
        {
            _segments.Clear();
            return;
        }

        var desiredPairs = new List<(Guid FromStopId, Guid ToStopId, int Position)>(orderedStops.Count - 1);
        for (var index = 0; index < orderedStops.Count - 1; index++)
        {
            desiredPairs.Add((orderedStops[index].Id, orderedStops[index + 1].Id, index + 1));
        }

        _segments.RemoveAll(existing =>
            !desiredPairs.Any(pair =>
                pair.FromStopId == existing.FromStopId &&
                pair.ToStopId == existing.ToStopId));

        foreach (var (fromStopId, toStopId, position) in desiredPairs)
        {
            var existing = _segments.FirstOrDefault(s =>
                s.FromStopId == fromStopId &&
                s.ToStopId == toStopId);

            if (existing != null)
            {
                existing.SetPosition(position);
            }
            else
            {
                var created = ItinerarySegment.Create(Id, fromStopId, toStopId, position);
                if (created.IsSuccess)
                {
                    _segments.Add(created.Value!);
                }
            }
        }
    }

    private static IItineraryState CreateState(ItineraryStatus status) => status switch
    {
        ItineraryStatus.Draft => new DraftState(),
        ItineraryStatus.Published => new PublishedState(),
        _ => new DraftState()
    };

    private static IParticipationState CreateParticipationState(ParticipationStatus status) => status switch
    {
        ParticipationStatus.Closed => new ClosedParticipationState(),
        ParticipationStatus.Open => new OpenParticipationState(),
        _ => new ClosedParticipationState()
    };
}
