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
    private readonly TimeProvider _clock;

    public ItineraryService(IItineraryRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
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
        var itinerary = await _repository.GetByIdAsync(itineraryId, cancellationToken);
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

        return await SubmitToSegmentAsync(itinerary, segmentId, request, authenticatedOperatorId, cancellationToken);
    }

    /// <summary>
    /// US08 AC02: Return the editable fields of the owner's proposal before copying it.
    /// </summary>
    public async Task<Result<SubmitExperienceProposalRequest>> GetProposalForCopyAsync(
        Guid sourceItineraryId,
        Guid proposalId,
        string authenticatedOperatorId,
        CancellationToken cancellationToken = default)
    {
        var result = await GetCopySourceAsync(sourceItineraryId, proposalId, authenticatedOperatorId, cancellationToken);
        if (result.IsFailure)
            return Result<SubmitExperienceProposalRequest>.Failure(result.Errors);

        return Result<SubmitExperienceProposalRequest>.Success(
            new CopyExperienceProposalRequest().ApplyTo(result.Value.Proposal));
    }

    /// <summary>
    /// US08 AC01-AC03: Copy an operator's own proposal with optional edits to another segment.
    /// </summary>
    public async Task<Result<ExperienceProposalResponse>> CopyProposalAsync(
        Guid sourceItineraryId,
        Guid proposalId,
        Guid targetItineraryId,
        Guid targetSegmentId,
        CopyExperienceProposalRequest? request,
        string authenticatedOperatorId,
        CancellationToken cancellationToken = default)
    {
        var result = await GetCopySourceAsync(sourceItineraryId, proposalId, authenticatedOperatorId, cancellationToken);
        if (result.IsFailure)
            return Result<ExperienceProposalResponse>.Failure(result.Errors);

        var (source, original) = result.Value;
        var eligibility = original.ValidateCopy(targetSegmentId);
        if (eligibility.IsFailure)
            return Result<ExperienceProposalResponse>.Failure(eligibility.Errors);

        var target = sourceItineraryId == targetItineraryId
            ? source
            : await _repository.GetByIdAsync(targetItineraryId, cancellationToken);
        if (target == null)
            return Result<ExperienceProposalResponse>.Failure("Target itinerary not found.");

        var data = (request ?? new CopyExperienceProposalRequest()).ApplyTo(original);
        return await SubmitToSegmentAsync(target, targetSegmentId, data, original.OperatorId,
            cancellationToken, original.Id);
    }

    private async Task<Result<(Itinerary Source, ExperienceProposal Proposal)>> GetCopySourceAsync(
        Guid sourceItineraryId,
        Guid proposalId,
        string authenticatedOperatorId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(authenticatedOperatorId))
            return Result<(Itinerary, ExperienceProposal)>.Failure("Authenticated operator is required.");

        var source = await _repository.GetByIdAsync(sourceItineraryId, cancellationToken);
        var original = source?.Proposals.SingleOrDefault(p => p.Id == proposalId);
        if (source == null || original == null)
            return Result<(Itinerary, ExperienceProposal)>.Failure("Source proposal not found.");

        if (!string.Equals(original.OperatorId, authenticatedOperatorId.Trim(), StringComparison.Ordinal))
            return Result<(Itinerary, ExperienceProposal)>.Failure("Only the proposal owner can copy it.");

        return Result<(Itinerary, ExperienceProposal)>.Success((source, original));
    }

    // US07 and US08 share validation, creation of independent time slots and the participation lock.
    private async Task<Result<ExperienceProposalResponse>> SubmitToSegmentAsync(
        Itinerary itinerary,
        Guid segmentId,
        SubmitExperienceProposalRequest? request,
        string operatorId,
        CancellationToken cancellationToken,
        Guid? sourceProposalId = null)
    {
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
            operatorId,
            request.Title,
            request.Description,
            request.Latitude ?? double.NaN,
            request.Longitude ?? double.NaN,
            ParsePricingType(request.PricingType),
            request.Price,
            request.DurationMinutes,
            sourceProposalId: sourceProposalId,
            copiedAtUtc: sourceProposalId.HasValue ? DateTime.UtcNow : null,
            timeSlots: slots,
            cancellationDeadlineHours: request.CancellationDeadlineHours);

        if (submitResult.IsFailure)
            return Result<ExperienceProposalResponse>.Failure(submitResult.Errors);

        if (!await _repository.TrySaveProposalAsync(itinerary.Id, cancellationToken))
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
        var itinerary = await _repository.GetByIdAsync(itineraryId, cancellationToken);
        var proposal = itinerary?.Proposals.SingleOrDefault(p => p.Id == proposalId);
        if (proposal == null)
            return Result<ExperienceProposalResponse>.Failure("Proposal not found.");

        if (!string.Equals(proposal.OperatorId, authenticatedOperatorId.Trim(), StringComparison.Ordinal))
            return Result<ExperienceProposalResponse>.Failure("Only the proposal owner can change its price.");

        var wasApproved = proposal.Status == ProposalStatus.Approved;
        var result = proposal.UpdatePrice(ParsePricingType(request.PricingType), request.Price);
        if (result.IsFailure)
            return Result<ExperienceProposalResponse>.Failure(result.Errors);

        if (wasApproved && proposal.Status == ProposalStatus.PendingApproval)
        {
            itinerary!.MarkPackagesRequiringUpdateForProposal(
                proposal.Id,
                $"Included experience '{proposal.Title}' returned to PendingApproval. The package must be updated and re-approved before it can be selected again.");
        }

        await _repository.SaveChangesAsync(cancellationToken);
        return Result<ExperienceProposalResponse>.Success(ExperienceProposalResponse.FromEntity(proposal));
    }

    /// <summary>
    /// US11 AC04, AC07: Only the owner can change the deadline without triggering another review.
    /// </summary>
    public async Task<Result<ExperienceProposalResponse>> UpdateCancellationDeadlineAsync(
        Guid itineraryId,
        Guid proposalId,
        UpdateCancellationDeadlineRequest? request,
        string authenticatedOperatorId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(authenticatedOperatorId))
            return Result<ExperienceProposalResponse>.Failure("Authenticated operator is required.");

        if (request == null)
            return Result<ExperienceProposalResponse>.Failure("Cancellation deadline payload is required.");

        var itinerary = await _repository.GetByIdAsync(itineraryId, cancellationToken);
        if (itinerary == null)
            return Result<ExperienceProposalResponse>.Failure("Itinerary not found.");

        var result = itinerary.UpdateProposalCancellationDeadline(
            proposalId,
            authenticatedOperatorId,
            request.CancellationDeadlineHours);
        if (result.IsFailure)
            return Result<ExperienceProposalResponse>.Failure(result.Errors);

        await _repository.SaveChangesAsync(cancellationToken);
        return Result<ExperienceProposalResponse>.Success(ExperienceProposalResponse.FromEntity(result.Value!));
    }

    public async Task<Result<ExperienceProposalResponse>> ApproveProposalAsync(
        Guid itineraryId,
        Guid proposalId,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default)
    {
        var itinerary = await _repository.GetByIdAsync(itineraryId, cancellationToken);
        if (itinerary == null)
            return Result<ExperienceProposalResponse>.Failure("Itinerary not found.");

        if (!IsAuthorizedEditor(itinerary, authenticatedEditorId))
            return Result<ExperienceProposalResponse>.Failure(
                "You are not authorized to moderate proposals for this itinerary.");

        var proposal = itinerary.Proposals.SingleOrDefault(p => p.Id == proposalId);
        if (proposal == null)
            return Result<ExperienceProposalResponse>.Failure("Proposal not found.");

        var approveResult = proposal.Approve();
        if (approveResult.IsFailure)
            return Result<ExperienceProposalResponse>.Failure(approveResult.Errors);

        await _repository.SaveChangesAsync(cancellationToken);
        return Result<ExperienceProposalResponse>.Success(ExperienceProposalResponse.FromEntity(proposal));
    }

    public async Task<Result<ExperienceProposalResponse>> WithdrawProposalAsync(
        Guid itineraryId,
        Guid proposalId,
        string authenticatedOperatorId,
        CancellationToken cancellationToken = default)
    {
        var itinerary = await _repository.GetByIdAsync(itineraryId, cancellationToken);
        if (itinerary == null)
            return Result<ExperienceProposalResponse>.Failure("Itinerary not found.");

        var withdrawResult = itinerary.WithdrawProposal(proposalId, authenticatedOperatorId);
        if (withdrawResult.IsFailure)
            return Result<ExperienceProposalResponse>.Failure(withdrawResult.Errors);

        await _repository.SaveChangesAsync(cancellationToken);
        return Result<ExperienceProposalResponse>.Success(
            ExperienceProposalResponse.FromEntity(withdrawResult.Value!));
    }

    public async Task<Result<TouristPersonalizationSummaryResponse>> EvaluatePersonalizationSummaryAsync(
        Guid itineraryId,
        EvaluatePersonalizationSummaryRequest? request,
        CancellationToken cancellationToken = default)
    {
        var itinerary = await _repository.GetByIdAsync(itineraryId, cancellationToken);
        if (itinerary == null || !itinerary.State.IsVisibleInPublicCatalog)
            return Result<TouristPersonalizationSummaryResponse>.Failure("Itinerary not found.");

        var experienceIds = request?.SelectedExperienceIds ?? Array.Empty<Guid>();
        var packages = new List<TouristPackageSelection>();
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

                packages.Add(new TouristPackageSelection(item.PackageId, item.SelectedVersionNumber));
            }
        }

        var evaluation = itinerary.EvaluateTouristSelection(experienceIds, packages);
        if (evaluation.IsFailure)
            return Result<TouristPersonalizationSummaryResponse>.Failure(evaluation.Errors);

        return EvaluateVisits(itinerary, evaluation.Value!, packages, request, _clock.GetUtcNow());
    }

    /// <summary>
    /// US12 AC04, AC07: Resolve visits against the current package versions without saving any dates.
    /// </summary>
    private static Result<TouristPersonalizationSummaryResponse> EvaluateVisits(
        Itinerary itinerary,
        TouristSelectionEvaluation selection,
        IReadOnlyList<TouristPackageSelection> packages,
        EvaluatePersonalizationSummaryRequest? request,
        DateTimeOffset now)
    {
        var proposals = itinerary.Proposals.ToDictionary(p => p.Id);
        var selectedIds = selection.SelectedExperienceIds
            .Concat(selection.SelectedPackages.SelectMany(p => p.IncludedProposalIds))
            .ToHashSet();
        var dates = new Dictionary<Guid, DateTimeOffset>();
        HashSet<Guid>? originalPackageItems = null;
        foreach (var item in request?.PlannedVisits ?? Array.Empty<PlannedVisitRequest?>())
        {
            if (item == null)
                return Result<TouristPersonalizationSummaryResponse>.Failure("A planned visit is required.");
            if (item.ExperienceId == Guid.Empty)
                return Result<TouristPersonalizationSummaryResponse>.Failure(
                    "Each planned visit must reference a selected experience.");
            if (!dates.TryAdd(item.ExperienceId, item.PlannedDateTime))
                return Result<TouristPersonalizationSummaryResponse>.Failure(
                    "Only one visit per experience can be planned.");

            if (!selectedIds.Contains(item.ExperienceId))
            {
                // A package can change or become unavailable between two summary requests.
                originalPackageItems ??= GetOriginalPackageItems(itinerary, packages);
                if (!originalPackageItems.Contains(item.ExperienceId))
                    return Result<TouristPersonalizationSummaryResponse>.Failure(
                        "Each planned visit must reference a selected experience.");
            }
        }

        var experiences = new Dictionary<Guid, SelectedExperienceSummaryResponse>();
        foreach (var id in selectedIds)
        {
            var visit = PlannedVisit.Evaluate(proposals[id], dates.TryGetValue(id, out var date) ? date : null, now);
            if (visit.IsFailure)
                return Result<TouristPersonalizationSummaryResponse>.Failure(
                    $"Experience '{id}': {visit.Errors[0]}");
            experiences.Add(id, SelectedExperienceSummaryResponse.FromVisit(proposals[id], visit.Value!));
        }

        var warnings = EvaluateDeselections(request?.DeselectedVisits, proposals, selectedIds, dates, now);
        if (warnings.IsFailure)
            return Result<TouristPersonalizationSummaryResponse>.Failure(warnings.Errors);

        return Result<TouristPersonalizationSummaryResponse>.Success(
            TouristPersonalizationSummaryResponse.FromEvaluation(itinerary, selection, experiences, warnings.Value!));
    }

    /// <summary>
    /// US12 AC04: Only dates from the original, publicly selectable package version can become obsolete.
    /// </summary>
    private static HashSet<Guid> GetOriginalPackageItems(
        Itinerary itinerary, IReadOnlyList<TouristPackageSelection> packages)
    {
        var versions = packages.DistinctBy(p => p.PackageId)
            .ToDictionary(p => p.PackageId, p => p.SelectedVersionNumber);
        var ids = new HashSet<Guid>();
        foreach (var package in itinerary.Packages)
        {
            if (!versions.TryGetValue(package.Id, out var number))
                continue;

            var version = package.Versions.SingleOrDefault(v => v.VersionNumber == number);
            // Operators can also withdraw pending versions that were never selectable.
            if (version?.Status is PackageVersionStatus.Approved or PackageVersionStatus.Archived ||
                (version?.Status == PackageVersionStatus.Withdrawn && version.ReviewedAtUtc.HasValue))
                ids.UnionWith(version.Items.Select(i => i.ProposalId));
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
            if (item == null || item.ExperienceId == Guid.Empty ||
                selectedIds.Contains(item.ExperienceId) || plannedDates.ContainsKey(item.ExperienceId) ||
                !removedIds.Add(item.ExperienceId) || !proposals.TryGetValue(item.ExperienceId, out var proposal))
                return Result<IReadOnlyList<CancellationWarningResponse>>.Failure(
                    "Each deselected visit must reference a distinct experience on this itinerary outside the selection.");

            if (PlannedVisit.HasExpired(proposal, item.PlannedDateTime, now))
                warnings.Add(new CancellationWarningResponse(item.ExperienceId,
                    SelectedExperienceSummaryResponse.ExpiredMessage));
        }

        return Result<IReadOnlyList<CancellationWarningResponse>>.Success(warnings);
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
}
