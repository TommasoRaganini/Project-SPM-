
using Application.DTOs.Requests;
using Application.DTOs.Responses;
using Application.Interfaces;
using Domain.Common;
using Domain.Entities;
using Domain.States;

namespace Application.Services;

public class ItineraryService : IItineraryService
{
    private readonly IItineraryRepository _repository;

    public ItineraryService(IItineraryRepository repository)
    {
        _repository = repository;
    }

    public async Task<Result<ItineraryResponse>> CreateDraftAsync(
        CreateItineraryRequest request,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default)
    {
        var createResult = Itinerary.CreateDraft(
            request.Title,
            request.Theme,
            request.Description,
            request.GeographicalArea,
            authenticatedEditorId);

        if (createResult.IsFailure)
        {
            return Result<ItineraryResponse>.Failure(createResult.Errors);
        }

        var itinerary = createResult.Value!;

        await _repository.AddAsync(itinerary, cancellationToken);
        await _repository.SaveChangesAsync(cancellationToken);

        return Result<ItineraryResponse>.Success(
            ItineraryResponse.FromEntity(itinerary));
    }

    public async Task<Result<ItineraryResponse>> GetDraftByIdAsync(
        Guid id,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default)
    {
        var itinerary = await _repository.GetByIdAsync(
            id, cancellationToken);

        if (itinerary == null)
        {
            return Result<ItineraryResponse>.Failure(
                "Itinerary not found.");
        }

        if (itinerary.Status == ItineraryStatus.Draft && !IsAuthorizedEditor(itinerary, authenticatedEditorId))
        {
            return Result<ItineraryResponse>.Failure(
                "You are not authorized to access this itinerary.");
        }

        return Result<ItineraryResponse>.Success(
            ItineraryResponse.FromEntity(itinerary));
    }

    public async Task<PublicCatalogResponse> GetPublicCatalogAsync(
        CancellationToken cancellationToken = default)
    {
        var list = await _repository.GetPublicCatalogAsync(
            cancellationToken);

        var items = list.Select(ItineraryResponse.FromEntity).ToList();

        var message = items.Count == 0
            ? "No published itineraries available at this time."
            : null;

        return new PublicCatalogResponse(items, message);
    }

    /// <summary>
    /// Retrieves a published itinerary with its ordered stops for public visualization.
    /// </summary>
    public async Task<Result<PublicItineraryDetailResponse>> GetPublishedItineraryByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var itinerary = await _repository.GetByIdAsync(id, cancellationToken);
        if (itinerary == null)
        {
            return Result<PublicItineraryDetailResponse>.Failure("Itinerary not found.");
        }

        if (itinerary.Status != ItineraryStatus.Published)
        {
            return Result<PublicItineraryDetailResponse>.Failure(
                "Itinerary is not published.");
        }

        return Result<PublicItineraryDetailResponse>.Success(
            PublicItineraryDetailResponse.FromEntity(itinerary));
    }

    /// <summary>
    /// Adds a new geolocated fixed stop to a draft itinerary.
    /// </summary>
    public async Task<Result<ItineraryStopResponse>> AddStopAsync(
        Guid itineraryId,
        CreateItineraryStopRequest request,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default)
    {
        var itinerary = await _repository.GetByIdAsync(
            itineraryId, cancellationToken);

        if (itinerary == null)
        {
            return Result<ItineraryStopResponse>.Failure(
                "Itinerary not found.");
        }

        if (!IsAuthorizedEditor(itinerary, authenticatedEditorId))
        {
            return Result<ItineraryStopResponse>.Failure(
                "You are not authorized to modify this itinerary.");
        }

        var result = itinerary.AddStop(
            request.Name,
            request.Description,
            request.Latitude,
            request.Longitude);

        if (result.IsFailure)
        {
            return Result<ItineraryStopResponse>.Failure(
                result.Errors);
        }

        await _repository.SaveChangesAsync(cancellationToken);

        return Result<ItineraryStopResponse>.Success(
            MapStopToResponse(result.Value!));
    }

    /// <summary>
    /// Updates an existing fixed stop in a draft itinerary.
    /// </summary>
    public async Task<Result<ItineraryStopResponse>> UpdateStopAsync(
        Guid itineraryId,
        Guid stopId,
        UpdateItineraryStopRequest request,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default)
    {
        var itinerary = await _repository.GetByIdAsync(
            itineraryId, cancellationToken);

        if (itinerary == null)
        {
            return Result<ItineraryStopResponse>.Failure(
                "Itinerary not found.");
        }

        if (!IsAuthorizedEditor(itinerary, authenticatedEditorId))
        {
            return Result<ItineraryStopResponse>.Failure(
                "You are not authorized to modify this itinerary.");
        }

        var result = itinerary.UpdateStop(
            stopId,
            request.Name,
            request.Description,
            request.Latitude,
            request.Longitude);

        if (result.IsFailure)
        {
            return Result<ItineraryStopResponse>.Failure(
                result.Errors);
        }

        await _repository.SaveChangesAsync(cancellationToken);

        return Result<ItineraryStopResponse>.Success(
            MapStopToResponse(result.Value!));
    }

    /// <summary>
    /// Retrieves all fixed stops belonging to an itinerary.
    /// Draft itineraries require responsible editor authorization.
    /// </summary>
    public async Task<Result<IEnumerable<ItineraryStopResponse>>> GetStopsAsync(
        Guid itineraryId,
        string? authenticatedEditorId = null,
        CancellationToken cancellationToken = default)
    {
        var itinerary = await _repository.GetByIdAsync(
            itineraryId, cancellationToken);

        if (itinerary == null)
        {
            return Result<IEnumerable<ItineraryStopResponse>>.Failure(
                "Itinerary not found.");
        }

        if (itinerary.Status == ItineraryStatus.Draft && !IsAuthorizedEditor(itinerary, authenticatedEditorId ?? string.Empty))
        {
            return Result<IEnumerable<ItineraryStopResponse>>.Failure(
                "You are not authorized to access this itinerary.");
        }

        var stops = itinerary.GetOrderedStops()
            .Select(MapStopToResponse)
            .ToList();

        return Result<IEnumerable<ItineraryStopResponse>>.Success(
            stops);
    }

    /// <summary>
    /// Validates and saves a new sequence for fixed stops in a draft itinerary.
    /// </summary>
    public async Task<Result<IReadOnlyList<ItineraryStopResponse>>> ReorderStopsAsync(
        Guid itineraryId,
        ReorderItineraryStopsRequest request,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default)
    {
        var itinerary = await _repository.GetByIdAsync(id: itineraryId, cancellationToken: cancellationToken);
        if (itinerary == null)
            return Result<IReadOnlyList<ItineraryStopResponse>>.Failure("Itinerary not found.");

        if (!IsAuthorizedEditor(itinerary, authenticatedEditorId))
            return Result<IReadOnlyList<ItineraryStopResponse>>.Failure(
                "You are not authorized to modify this itinerary.");

        var result = itinerary.ReorderStops(request.StopIds);
        if (result.IsFailure)
            return Result<IReadOnlyList<ItineraryStopResponse>>.Failure(result.Errors);

        await _repository.SaveChangesAsync(cancellationToken);
        return Result<IReadOnlyList<ItineraryStopResponse>>.Success(
            result.Value!.Select(MapStopToResponse).ToList());
    }

    /// <summary>
    /// Returns the itinerary segments connecting consecutive stops in saved order.
    /// Draft itineraries require responsible editor authorization.
    /// </summary>
    public async Task<Result<IReadOnlyList<ItinerarySegmentResponse>>> GetSegmentsAsync(
        Guid itineraryId,
        string? authenticatedEditorId = null,
        CancellationToken cancellationToken = default)
    {
        var itinerary = await _repository.GetByIdAsync(itineraryId, cancellationToken);
        if (itinerary == null)
            return Result<IReadOnlyList<ItinerarySegmentResponse>>.Failure("Itinerary not found.");

        if (itinerary.Status == ItineraryStatus.Draft && !IsAuthorizedEditor(itinerary, authenticatedEditorId ?? string.Empty))
            return Result<IReadOnlyList<ItinerarySegmentResponse>>.Failure(
                "You are not authorized to access this itinerary.");

        var orderedSegments = itinerary.GetOrderedSegments().ToList();
        if (orderedSegments.Count > 0)
        {
            var mapped = orderedSegments
                .Select(segment => new ItinerarySegmentResponse(segment.FromStopId, segment.ToStopId))
                .ToList();
            return Result<IReadOnlyList<ItinerarySegmentResponse>>.Success(mapped);
        }

        var stops = itinerary.GetOrderedStops().ToList();
        var fallbackSegments = stops.Zip(stops.Skip(1),
            (from, to) => new ItinerarySegmentResponse(from.Id, to.Id)).ToList();
        return Result<IReadOnlyList<ItinerarySegmentResponse>>.Success(fallbackSegments);
    }

    /// <summary>
    /// Returns detailed segments including segment identifiers and stop names.
    /// Draft itineraries require responsible editor authorization.
    /// </summary>
    public async Task<Result<IReadOnlyList<ItinerarySegmentDetailResponse>>> GetDetailedSegmentsAsync(
        Guid itineraryId,
        string? authenticatedEditorId = null,
        CancellationToken cancellationToken = default)
    {
        var itinerary = await _repository.GetByIdAsync(itineraryId, cancellationToken);
        if (itinerary == null)
            return Result<IReadOnlyList<ItinerarySegmentDetailResponse>>.Failure("Itinerary not found.");

        if (itinerary.Status == ItineraryStatus.Draft && !IsAuthorizedEditor(itinerary, authenticatedEditorId ?? string.Empty))
            return Result<IReadOnlyList<ItinerarySegmentDetailResponse>>.Failure(
                "You are not authorized to access this itinerary.");

        return Result<IReadOnlyList<ItinerarySegmentDetailResponse>>.Success(
            MapDetailedSegments(itinerary));
    }

    /// <summary>
    /// Validates prerequisites and publishes a draft itinerary.
    /// </summary>
    public async Task<Result<ItineraryResponse>> PublishItineraryAsync(
        Guid id,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default)
    {
        var itinerary = await _repository.GetByIdAsync(id, cancellationToken);
        if (itinerary == null)
            return Result<ItineraryResponse>.Failure("Itinerary not found.");

        if (!IsAuthorizedEditor(itinerary, authenticatedEditorId))
            return Result<ItineraryResponse>.Failure(
                "You are not authorized to publish this itinerary.");

        var publishResult = itinerary.Publish();
        if (publishResult.IsFailure)
            return Result<ItineraryResponse>.Failure(publishResult.Errors);

        await _repository.SaveChangesAsync(cancellationToken);

        return Result<ItineraryResponse>.Success(
            ItineraryResponse.FromEntity(itinerary));
    }

    public async Task<Result<ItineraryParticipationResponse>> OpenParticipationAsync(
        Guid id,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default)
    {
        var itinerary = await _repository.GetByIdAsync(id, cancellationToken);
        if (itinerary == null)
            return Result<ItineraryParticipationResponse>.Failure("Itinerary not found.");

        if (!IsAuthorizedEditor(itinerary, authenticatedEditorId))
            return Result<ItineraryParticipationResponse>.Failure(
                "You are not authorized to modify participation for this itinerary.");

        var openResult = itinerary.OpenParticipation(authenticatedEditorId);
        if (openResult.IsFailure)
            return Result<ItineraryParticipationResponse>.Failure(openResult.Errors);

        await _repository.SaveChangesAsync(cancellationToken);

        return Result<ItineraryParticipationResponse>.Success(
            MapParticipationToResponse(itinerary, includeHistory: true));
    }

    public async Task<Result<ItineraryParticipationResponse>> CloseParticipationAsync(
        Guid id,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default)
    {
        var itinerary = await _repository.GetByIdAsync(id, cancellationToken);
        if (itinerary == null)
            return Result<ItineraryParticipationResponse>.Failure("Itinerary not found.");

        if (!IsAuthorizedEditor(itinerary, authenticatedEditorId))
            return Result<ItineraryParticipationResponse>.Failure(
                "You are not authorized to modify participation for this itinerary.");

        var closeResult = itinerary.CloseParticipation(authenticatedEditorId);
        if (closeResult.IsFailure)
            return Result<ItineraryParticipationResponse>.Failure(closeResult.Errors);

        await _repository.SaveChangesAsync(cancellationToken);

        return Result<ItineraryParticipationResponse>.Success(
            MapParticipationToResponse(itinerary, includeHistory: true));
    }

    public async Task<Result<ItineraryParticipationResponse>> UpdateParticipationStatusAsync(
        Guid id,
        UpdateParticipationStatusRequest request,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default)
    {
        var itinerary = await _repository.GetByIdAsync(id, cancellationToken);
        if (itinerary == null)
            return Result<ItineraryParticipationResponse>.Failure("Itinerary not found.");

        if (!IsAuthorizedEditor(itinerary, authenticatedEditorId))
            return Result<ItineraryParticipationResponse>.Failure(
                "You are not authorized to modify participation for this itinerary.");

        if (!itinerary.State.CanManageParticipation)
            return Result<ItineraryParticipationResponse>.Failure(
                "Participation can only be managed for published itineraries.");

        var status = request?.Status?.Trim();
        var open = string.Equals(status, nameof(ParticipationStatus.Open), StringComparison.OrdinalIgnoreCase);
        if (!open && !string.Equals(status, nameof(ParticipationStatus.Closed), StringComparison.OrdinalIgnoreCase))
        {
            return Result<ItineraryParticipationResponse>.Failure(
                "Participation status must be either 'Open' or 'Closed'.");
        }

        var transitionResult = open
            ? itinerary.OpenParticipation(authenticatedEditorId)
            : itinerary.CloseParticipation(authenticatedEditorId);

        if (transitionResult.IsFailure)
            return Result<ItineraryParticipationResponse>.Failure(transitionResult.Errors);

        await _repository.SaveChangesAsync(cancellationToken);

        return Result<ItineraryParticipationResponse>.Success(
            MapParticipationToResponse(itinerary, includeHistory: true));
    }

    public async Task<Result<ItineraryParticipationResponse>> GetParticipationAsync(
        Guid id,
        string? authenticatedEditorId = null,
        CancellationToken cancellationToken = default)
    {
        var itinerary = await _repository.GetByIdAsync(id, cancellationToken);
        if (itinerary == null)
            return Result<ItineraryParticipationResponse>.Failure("Itinerary not found.");

        var isOwner = IsAuthorizedEditor(itinerary, authenticatedEditorId ?? string.Empty);
        if (itinerary.Status == ItineraryStatus.Draft && !isOwner)
            return Result<ItineraryParticipationResponse>.Failure(
                "You are not authorized to access this itinerary.");

        return Result<ItineraryParticipationResponse>.Success(
            MapParticipationToResponse(itinerary, includeHistory: isOwner));
    }

    public async Task<Result<IReadOnlyList<ParticipationHistoryEntryResponse>>> GetParticipationHistoryAsync(
        Guid id,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default)
    {
        var itinerary = await _repository.GetByIdAsync(id, cancellationToken);
        if (itinerary == null)
            return Result<IReadOnlyList<ParticipationHistoryEntryResponse>>.Failure("Itinerary not found.");

        if (!IsAuthorizedEditor(itinerary, authenticatedEditorId))
            return Result<IReadOnlyList<ParticipationHistoryEntryResponse>>.Failure(
                "You are not authorized to access participation history for this itinerary.");

        var history = itinerary.GetParticipationHistory()
            .Select(ParticipationHistoryEntryResponse.FromEntity)
            .ToList();

        return Result<IReadOnlyList<ParticipationHistoryEntryResponse>>.Success(history);
    }

    public async Task<Result<IReadOnlyList<ItineraryResponse>>> GetOpenItinerariesForOperatorsAsync(
        string authenticatedOperatorId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(authenticatedOperatorId))
            return Result<IReadOnlyList<ItineraryResponse>>.Failure(
                "Authentication as an economic operator is required.");

        var itineraries = await _repository.GetOpenForParticipationAsync(cancellationToken);
        var mapped = itineraries.Select(ItineraryResponse.FromEntity).ToList();

        return Result<IReadOnlyList<ItineraryResponse>>.Success(mapped);
    }

    public async Task<Result<ExperienceProposalResponse>> SubmitProposalAsync(
        Guid itineraryId,
        Guid segmentId,
        SubmitExperienceProposalRequest request,
        string authenticatedOperatorId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(authenticatedOperatorId))
            return Result<ExperienceProposalResponse>.Failure(
                "Authentication as an economic operator is required to submit proposals.");

        var itinerary = await _repository.GetByIdAsync(itineraryId, cancellationToken);
        if (itinerary == null)
            return Result<ExperienceProposalResponse>.Failure("Itinerary not found.");

        var eligibility = itinerary.ValidateProposalSubmission(segmentId);
        if (eligibility.IsFailure)
            return Result<ExperienceProposalResponse>.Failure(eligibility.Errors);

        if (request == null)
            return Result<ExperienceProposalResponse>.Failure("Proposal payload is required.");

        var slots = new List<ExperienceTimeSlot>();
        if (request.TimeSlots != null)
        {
            for (var index = 0; index < request.TimeSlots.Count; index++)
            {
                var input = request.TimeSlots[index];
                var slot = ExperienceTimeSlot.Create(input?.Day, input?.StartTime, input?.EndTime);
                if (slot.IsFailure)
                    return Result<ExperienceProposalResponse>.Failure($"TimeSlots[{index}]: {slot.Errors[0]}");

                slots.Add(slot.Value!);
            }
        }

        var submitResult = itinerary.SubmitProposal(
            segmentId,
            authenticatedOperatorId,
            request.Title,
            request.Description,
            request.Latitude ?? double.NaN,
            request.Longitude ?? double.NaN,
            ParsePricingType(request.PricingType),
            request.Price,
            request.DurationMinutes,
            timeSlots: slots);

        if (submitResult.IsFailure)
            return Result<ExperienceProposalResponse>.Failure(submitResult.Errors);

        if (!await _repository.TrySaveProposalAsync(itineraryId, cancellationToken))
            return Result<ExperienceProposalResponse>.Failure(ClosedParticipationState.ClosedProposalRejectionMessage);

        return Result<ExperienceProposalResponse>.Success(
            ExperienceProposalResponse.FromEntity(submitResult.Value!));
    }

    /// <summary>
    /// US07 AC10: Only the proposal owner can change its price.
    /// </summary>
    public async Task<Result<ExperienceProposalResponse>> UpdateProposalPriceAsync(
        Guid itineraryId,
        Guid proposalId,
        UpdateProposalPriceRequest request,
        string authenticatedOperatorId,
        CancellationToken cancellationToken = default)
    {
        var itinerary = await _repository.GetByIdAsync(id: itineraryId, cancellationToken: cancellationToken);
        var proposal = itinerary?.Proposals.SingleOrDefault(p => p.Id == proposalId);
        if (proposal == null)
            return Result<ExperienceProposalResponse>.Failure("Proposal not found.");

        if (!string.Equals(proposal.OperatorId, authenticatedOperatorId.Trim(), StringComparison.Ordinal))
            return Result<ExperienceProposalResponse>.Failure("Only the proposal owner can change its price.");

        var result = proposal.UpdatePrice(ParsePricingType(request.PricingType), request.Price);
        if (result.IsFailure)
            return Result<ExperienceProposalResponse>.Failure(result.Errors);

        await _repository.SaveChangesAsync(cancellationToken);
        return Result<ExperienceProposalResponse>.Success(ExperienceProposalResponse.FromEntity(proposal));
    }

    private static ExperiencePricingType? ParsePricingType(string? value)
    {
        var type = value?.Trim();
        if (string.Equals(type, nameof(ExperiencePricingType.Free), StringComparison.OrdinalIgnoreCase))
            return ExperiencePricingType.Free;
        if (string.Equals(type, nameof(ExperiencePricingType.Paid), StringComparison.OrdinalIgnoreCase))
            return ExperiencePricingType.Paid;

        return null;
    }

    private static bool IsAuthorizedEditor(
        Itinerary itinerary,
        string authenticatedEditorId)
    {
        return !string.IsNullOrWhiteSpace(authenticatedEditorId)
            && string.Equals(
                itinerary.ResponsibleEditorId,
                authenticatedEditorId.Trim(),
                StringComparison.Ordinal);
    }

    private static ItineraryStopResponse MapStopToResponse(
        ItineraryStop stop)
    {
        return new ItineraryStopResponse
        {
            Id = stop.Id,
            ItineraryId = stop.ItineraryId,
            Name = stop.Name,
            Description = stop.Description,
            Latitude = stop.Latitude,
            Longitude = stop.Longitude,
            Position = stop.Position
        };
    }

    private static IReadOnlyList<ItinerarySegmentDetailResponse> MapDetailedSegments(
        Itinerary itinerary)
    {
        var stopsById = itinerary.Stops.ToDictionary(s => s.Id, s => s.Name);

        return itinerary.GetOrderedSegments()
            .Select(segment => new ItinerarySegmentDetailResponse(
                segment.Id,
                segment.ItineraryId,
                segment.Position,
                segment.FromStopId,
                stopsById.TryGetValue(segment.FromStopId, out var fromName) ? fromName : string.Empty,
                segment.ToStopId,
                stopsById.TryGetValue(segment.ToStopId, out var toName) ? toName : string.Empty))
            .ToList();
    }

    private static ItineraryParticipationResponse MapParticipationToResponse(
        Itinerary itinerary,
        bool includeHistory)
    {
        var history = includeHistory
            ? itinerary.GetParticipationHistory()
                .Select(ParticipationHistoryEntryResponse.FromEntity)
                .ToList()
            : new List<ParticipationHistoryEntryResponse>();

        return new ItineraryParticipationResponse(
            itinerary.Id,
            itinerary.Status.ToString(),
            itinerary.ParticipationStatus.ToString(),
            itinerary.ParticipationState.CanAcceptProposals,
            MapDetailedSegments(itinerary),
            history);
    }

    /// <summary>
    /// US08 AC01-AC02: Copies an operator's own proposal
    /// to a segment of an itinerary open to participation,
    /// allowing the operator to modify the copied data.
    /// US08 AC04: Rejects the copy if the target segment
    /// is the same as the original proposal's segment.
    /// US08 AC05: Rejects the copy if the proposal does not
    /// belong to the authenticated operator, the target segment
    /// does not exist, or target itinerary participation is closed.
    /// </summary>
    public async Task<Result<ExperienceProposalResponse>> CopyProposalAsync(
        Guid sourceItineraryId,
        Guid proposalId,
        Guid targetItineraryId,
        Guid targetSegmentId,
        SubmitExperienceProposalRequest request,
        string authenticatedOperatorId,
        CancellationToken cancellationToken = default)
    {
        // Check authenticated operator.
        if (string.IsNullOrWhiteSpace(authenticatedOperatorId))
        {
            return Result<ExperienceProposalResponse>.Failure(
                "Authenticated operator is required.");
        }

        // Check request.
        if (request == null)
        {
            return Result<ExperienceProposalResponse>.Failure(
                "Proposal payload is required.");
        }

        // Retrieve the source itinerary and original proposal.
        var sourceItinerary = await _repository.GetByIdAsync(
            sourceItineraryId,
            cancellationToken);

        var originalProposal = sourceItinerary?.Proposals
            .SingleOrDefault(p => p.Id == proposalId);

        if (originalProposal == null)
        {
            return Result<ExperienceProposalResponse>.Failure(
                "Source proposal not found.");
        }

        // Only the owner can copy the proposal.
        if (!string.Equals(
            originalProposal.OperatorId,
            authenticatedOperatorId.Trim(),
            StringComparison.Ordinal))
        {
            return Result<ExperienceProposalResponse>.Failure(
                "Only the proposal owner can copy it.");
        }

        // Retrieve the target itinerary.
        var targetItinerary = await _repository.GetByIdAsync(
            targetItineraryId,
            cancellationToken);

        if (targetItinerary == null)
        {
            return Result<ExperienceProposalResponse>.Failure(
                "Target itinerary not found.");
        }

        // Validate target itinerary and segment.
        var targetValidation = targetItinerary.ValidateProposalSubmission(
            targetSegmentId);

        if (targetValidation.IsFailure)
        {
            return Result<ExperienceProposalResponse>.Failure(
                targetValidation.Errors);
        }

        // US08 AC04: A proposal cannot be copied to its original segment.
        if (originalProposal.SegmentId == targetSegmentId)
        {
            return Result<ExperienceProposalResponse>.Failure(
                "A proposal cannot be copied to the same segment as the original proposal.");
        }

        // Create new time slots using the data supplied in the request.
        // US08 AC06: Each time slot is recreated as a new entity,
        // so the copied proposal does not share time slot instances with the original.
        var copiedTimeSlots = new List<ExperienceTimeSlot>();

        if (request.TimeSlots != null)
        {
            for (var index = 0; index < request.TimeSlots.Count; index++)
            {
                var input = request.TimeSlots[index];

                var slotResult = ExperienceTimeSlot.Create(
                    input?.Day,
                    input?.StartTime,
                    input?.EndTime);

                if (slotResult.IsFailure)
                {
                    return Result<ExperienceProposalResponse>.Failure(
                        $"TimeSlots[{index}]: {slotResult.Errors[0]}");
                }

                copiedTimeSlots.Add(slotResult.Value!);
            }
        }

        // Create the copied proposal with the data supplied by the operator.
        // US08 AC06: Preserve the original proposal identifier and the UTC
        // timestamp of the copy. The new proposal is a separate entity,
        // so subsequent changes to one proposal do not automatically affect the other.
        var copyResult = targetItinerary.SubmitProposal(
            targetSegmentId,
            authenticatedOperatorId.Trim(),
            request.Title,
            request.Description,
            request.Latitude ?? double.NaN,
            request.Longitude ?? double.NaN,
            ParsePricingType(request.PricingType),
            request.Price,
            request.DurationMinutes,
            // US08 AC06: Store the link to the original proposal and the copy timestamp.
            sourceProposalId: originalProposal.Id,
            copiedAtUtc: DateTime.UtcNow,
            timeSlots: copiedTimeSlots);

        if (copyResult.IsFailure)
        {
            return Result<ExperienceProposalResponse>.Failure(
                copyResult.Errors);
        }

        // Persist the copied proposal.
        // US08 AC06: Save the new proposal and its original-proposal reference.
        // The original proposal is not modified by this operation.
        var saved = await _repository.TrySaveProposalAsync(
            targetItineraryId,
            cancellationToken);

        if (!saved)
        {
            return Result<ExperienceProposalResponse>.Failure(
                ClosedParticipationState.ClosedProposalRejectionMessage);
        }

        return Result<ExperienceProposalResponse>.Success(
            ExperienceProposalResponse.FromEntity(copyResult.Value!));
    }
}
