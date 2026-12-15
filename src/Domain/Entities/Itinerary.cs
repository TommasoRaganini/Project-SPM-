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
        IReadOnlyList<ExperienceTimeSlot>? timeSlots = null)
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
            timeSlots);

        if (proposalResult.IsFailure)
        {
            return proposalResult;
        }

        _proposals.Add(proposalResult.Value!);
        return proposalResult;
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
