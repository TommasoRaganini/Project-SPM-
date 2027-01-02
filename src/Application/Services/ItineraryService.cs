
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
            return Result<ItineraryResponse>.Failure(createResult.ErrorType, createResult.Errors);

        var itinerary = createResult.Value!;

        await _repository.AddAsync(itinerary, cancellationToken);
        await _repository.SaveChangesAsync(cancellationToken);

        return Result<ItineraryResponse>.Success(ItineraryResponse.FromEntity(itinerary));
    }

    public async Task<Result<ItineraryResponse>> GetDraftByIdAsync(
        Guid id,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default)
    {
        var loaded = await LoadForReadAsync(id, authenticatedEditorId, cancellationToken);
        if (loaded.IsFailure)
            return Result<ItineraryResponse>.Failure(loaded.ErrorType, loaded.Errors);

        return Result<ItineraryResponse>.Success(ItineraryResponse.FromEntity(loaded.Value!));
    }

    public async Task<Result<ItineraryStopResponse>> AddStopAsync(
        Guid itineraryId,
        CreateItineraryStopRequest request,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default)
    {
        var loaded = await LoadForEditorAsync(
            itineraryId, authenticatedEditorId, "You are not authorized to modify this itinerary.", cancellationToken);
        if (loaded.IsFailure)
            return Result<ItineraryStopResponse>.Failure(loaded.ErrorType, loaded.Errors);

        var result = loaded.Value!.AddStop(
            request.Name,
            request.Description,
            request.Latitude,
            request.Longitude);

        if (result.IsFailure)
            return Result<ItineraryStopResponse>.Failure(result.ErrorType, result.Errors);

        await _repository.SaveChangesAsync(cancellationToken);

        return Result<ItineraryStopResponse>.Success(ItineraryStopResponse.FromEntity(result.Value!));
    }

    public async Task<Result<ItineraryStopResponse>> UpdateStopAsync(
        Guid itineraryId,
        Guid stopId,
        UpdateItineraryStopRequest request,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default)
    {
        var loaded = await LoadForEditorAsync(
            itineraryId, authenticatedEditorId, "You are not authorized to modify this itinerary.", cancellationToken);
        if (loaded.IsFailure)
            return Result<ItineraryStopResponse>.Failure(loaded.ErrorType, loaded.Errors);

        var result = loaded.Value!.UpdateStop(
            stopId,
            request.Name,
            request.Description,
            request.Latitude,
            request.Longitude);

        if (result.IsFailure)
            return Result<ItineraryStopResponse>.Failure(result.ErrorType, result.Errors);

        await _repository.SaveChangesAsync(cancellationToken);

        return Result<ItineraryStopResponse>.Success(ItineraryStopResponse.FromEntity(result.Value!));
    }

    public async Task<Result<IEnumerable<ItineraryStopResponse>>> GetStopsAsync(
        Guid itineraryId,
        string? authenticatedEditorId = null,
        CancellationToken cancellationToken = default)
    {
        var loaded = await LoadForReadAsync(itineraryId, authenticatedEditorId, cancellationToken);
        if (loaded.IsFailure)
            return Result<IEnumerable<ItineraryStopResponse>>.Failure(loaded.ErrorType, loaded.Errors);

        var stops = loaded.Value!.GetOrderedStops()
            .Select(ItineraryStopResponse.FromEntity)
            .ToList();

        return Result<IEnumerable<ItineraryStopResponse>>.Success(stops);
    }

    public async Task<Result<IReadOnlyList<ItineraryStopResponse>>> ReorderStopsAsync(
        Guid itineraryId,
        ReorderItineraryStopsRequest request,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default)
    {
        var loaded = await LoadForEditorAsync(
            itineraryId, authenticatedEditorId, "You are not authorized to modify this itinerary.", cancellationToken);
        if (loaded.IsFailure)
            return Result<IReadOnlyList<ItineraryStopResponse>>.Failure(loaded.ErrorType, loaded.Errors);

        var result = loaded.Value!.ReorderStops(request.StopIds);
        if (result.IsFailure)
            return Result<IReadOnlyList<ItineraryStopResponse>>.Failure(result.ErrorType, result.Errors);

        await _repository.SaveChangesAsync(cancellationToken);
        return Result<IReadOnlyList<ItineraryStopResponse>>.Success(
            result.Value!.Select(ItineraryStopResponse.FromEntity).ToList());
    }

    public async Task<Result<IReadOnlyList<ItinerarySegmentResponse>>> GetSegmentsAsync(
        Guid itineraryId,
        string? authenticatedEditorId = null,
        CancellationToken cancellationToken = default)
    {
        var loaded = await LoadForReadAsync(itineraryId, authenticatedEditorId, cancellationToken);
        if (loaded.IsFailure)
            return Result<IReadOnlyList<ItinerarySegmentResponse>>.Failure(loaded.ErrorType, loaded.Errors);

        var itinerary = loaded.Value!;
        var orderedSegments = itinerary.GetOrderedSegments().ToList();

        if (orderedSegments.Count > 0)
        {
            var mapped = orderedSegments
                .Select(segment => new ItinerarySegmentResponse(
                    segment.FromStopId,
                    segment.ToStopId,
                    segment.IsRankingEnabled))
                .ToList();

            return Result<IReadOnlyList<ItinerarySegmentResponse>>.Success(mapped);
        }

        var stops = itinerary.GetOrderedStops().ToList();
        var fallbackSegments = stops.Zip(
                stops.Skip(1),
                (from, to) => new ItinerarySegmentResponse(from.Id, to.Id))
            .ToList();

        return Result<IReadOnlyList<ItinerarySegmentResponse>>.Success(fallbackSegments);
    }

    public async Task<Result<IReadOnlyList<ItinerarySegmentDetailResponse>>> GetDetailedSegmentsAsync(
        Guid itineraryId,
        string? authenticatedEditorId = null,
        CancellationToken cancellationToken = default)
    {
        var loaded = await LoadForReadAsync(itineraryId, authenticatedEditorId, cancellationToken);
        if (loaded.IsFailure)
            return Result<IReadOnlyList<ItinerarySegmentDetailResponse>>.Failure(loaded.ErrorType, loaded.Errors);

        return Result<IReadOnlyList<ItinerarySegmentDetailResponse>>.Success(
            MapDetailedSegments(loaded.Value!));
    }

    /// <summary>
    /// Enables experience ranking for a segment.
    /// US14 AC01 and AC08.
    /// </summary>
    public async Task<Result<ItinerarySegmentDetailResponse>> EnableSegmentRankingAsync(
        Guid itineraryId,
        Guid segmentId,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default)
    {
        return await SetSegmentRankingAsync(
            itineraryId,
            segmentId,
            authenticatedEditorId,
            enabled: true,
            cancellationToken);
    }

    /// <summary>
    /// Disables experience ranking for a segment.
    /// US14 AC01 and AC08.
    /// </summary>
    public async Task<Result<ItinerarySegmentDetailResponse>> DisableSegmentRankingAsync(
        Guid itineraryId,
        Guid segmentId,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default)
    {
        return await SetSegmentRankingAsync(
            itineraryId,
            segmentId,
            authenticatedEditorId,
            enabled: false,
            cancellationToken);
    }

    private async Task<Result<ItinerarySegmentDetailResponse>> SetSegmentRankingAsync(
        Guid itineraryId,
        Guid segmentId,
        string authenticatedEditorId,
        bool enabled,
        CancellationToken cancellationToken)
    {
        var loaded = await LoadSegmentForRankingAsync(
            itineraryId,
            segmentId,
            authenticatedEditorId,
            cancellationToken);

        if (loaded.IsFailure)
            return Result<ItinerarySegmentDetailResponse>.Failure(loaded.ErrorType, loaded.Errors);

        var (itinerary, segment) = loaded.Value;

        segment.SetRankingEnabled(enabled);

        await _repository.SaveChangesAsync(cancellationToken);

        return Result<ItinerarySegmentDetailResponse>.Success(
            MapDetailedSegment(itinerary, segment));
    }

    public async Task<Result<ItineraryResponse>> PublishItineraryAsync(
        Guid id,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default)
    {
        var loaded = await LoadForEditorAsync(
            id, authenticatedEditorId, "You are not authorized to publish this itinerary.", cancellationToken);
        if (loaded.IsFailure)
            return Result<ItineraryResponse>.Failure(loaded.ErrorType, loaded.Errors);

        var itinerary = loaded.Value!;
        var publishResult = itinerary.Publish();
        if (publishResult.IsFailure)
            return Result<ItineraryResponse>.Failure(publishResult.ErrorType, publishResult.Errors);

        await _repository.SaveChangesAsync(cancellationToken);

        return Result<ItineraryResponse>.Success(ItineraryResponse.FromEntity(itinerary));
    }

    public async Task<Result<ItineraryParticipationResponse>> OpenParticipationAsync(
        Guid id,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default)
    {
        var loaded = await LoadForEditorAsync(
            id, authenticatedEditorId, "You are not authorized to modify participation for this itinerary.", cancellationToken);
        if (loaded.IsFailure)
            return Result<ItineraryParticipationResponse>.Failure(loaded.ErrorType, loaded.Errors);

        var itinerary = loaded.Value!;
        var openResult = itinerary.OpenParticipation(authenticatedEditorId, _clock.GetUtcNow().UtcDateTime);
        if (openResult.IsFailure)
            return Result<ItineraryParticipationResponse>.Failure(openResult.ErrorType, openResult.Errors);

        await _repository.SaveChangesAsync(cancellationToken);

        return Result<ItineraryParticipationResponse>.Success(
            MapParticipationToResponse(itinerary, includeHistory: true));
    }

    public async Task<Result<ItineraryParticipationResponse>> CloseParticipationAsync(
        Guid id,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default)
    {
        var loaded = await LoadForEditorAsync(
            id, authenticatedEditorId, "You are not authorized to modify participation for this itinerary.", cancellationToken);
        if (loaded.IsFailure)
            return Result<ItineraryParticipationResponse>.Failure(loaded.ErrorType, loaded.Errors);

        var itinerary = loaded.Value!;
        var closeResult = itinerary.CloseParticipation(authenticatedEditorId, _clock.GetUtcNow().UtcDateTime);
        if (closeResult.IsFailure)
            return Result<ItineraryParticipationResponse>.Failure(closeResult.ErrorType, closeResult.Errors);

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
        var loaded = await LoadForEditorAsync(
            id, authenticatedEditorId, "You are not authorized to modify participation for this itinerary.", cancellationToken);
        if (loaded.IsFailure)
            return Result<ItineraryParticipationResponse>.Failure(loaded.ErrorType, loaded.Errors);

        var itinerary = loaded.Value!;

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

        var now = _clock.GetUtcNow().UtcDateTime;
        var transitionResult = open
            ? itinerary.OpenParticipation(authenticatedEditorId, now)
            : itinerary.CloseParticipation(authenticatedEditorId, now);

        if (transitionResult.IsFailure)
            return Result<ItineraryParticipationResponse>.Failure(transitionResult.ErrorType, transitionResult.Errors);

        await _repository.SaveChangesAsync(cancellationToken);

        return Result<ItineraryParticipationResponse>.Success(
            MapParticipationToResponse(itinerary, includeHistory: true));
    }

    public async Task<Result<ItineraryParticipationResponse>> GetParticipationAsync(
        Guid id,
        string? authenticatedEditorId = null,
        CancellationToken cancellationToken = default)
    {
        var loaded = await LoadForReadAsync(id, authenticatedEditorId, cancellationToken);
        if (loaded.IsFailure)
            return Result<ItineraryParticipationResponse>.Failure(loaded.ErrorType, loaded.Errors);

        var itinerary = loaded.Value!;
        var isOwner = IsAuthorizedEditor(itinerary, authenticatedEditorId ?? string.Empty);

        return Result<ItineraryParticipationResponse>.Success(
            MapParticipationToResponse(itinerary, includeHistory: isOwner));
    }

    public async Task<Result<IReadOnlyList<ParticipationHistoryEntryResponse>>> GetParticipationHistoryAsync(
        Guid id,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default)
    {
        var loaded = await LoadForEditorAsync(
            id, authenticatedEditorId, "You are not authorized to access participation history for this itinerary.", cancellationToken);
        if (loaded.IsFailure)
            return Result<IReadOnlyList<ParticipationHistoryEntryResponse>>.Failure(loaded.ErrorType, loaded.Errors);

        var history = loaded.Value!.GetParticipationHistory()
            .Select(ParticipationHistoryEntryResponse.FromEntity)
            .ToList();

        return Result<IReadOnlyList<ParticipationHistoryEntryResponse>>.Success(history);
    }

    public async Task<Result<IReadOnlyList<ItineraryResponse>>> GetOpenItinerariesForOperatorsAsync(
        string authenticatedOperatorId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(authenticatedOperatorId))
            return Result<IReadOnlyList<ItineraryResponse>>.Forbidden(
                "Authentication as an economic operator is required.");

        var itineraries = await _repository.GetOpenForParticipationAsync(cancellationToken);
        var mapped = itineraries.Select(ItineraryResponse.FromEntity).ToList();

        return Result<IReadOnlyList<ItineraryResponse>>.Success(mapped);
    }

    private async Task<Result<(Itinerary Itinerary, ItinerarySegment Segment)>> LoadSegmentForRankingAsync(
        Guid itineraryId,
        Guid segmentId,
        string authenticatedEditorId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(authenticatedEditorId))
            return Result<(Itinerary, ItinerarySegment)>.Forbidden(
                "Authentication as the responsible editor is required.");

        var itinerary = await _repository.GetByIdAsync(
            itineraryId,
            cancellationToken);

        if (itinerary == null)
            return Result<(Itinerary, ItinerarySegment)>.NotFound("Itinerary not found.");

        if (!IsAuthorizedEditor(itinerary, authenticatedEditorId))
            return Result<(Itinerary, ItinerarySegment)>.Forbidden(
                "You are not authorized to manage ranking for this itinerary.");

        var segment = itinerary.GetOrderedSegments()
            .FirstOrDefault(x => x.Id == segmentId);

        if (segment == null)
            return Result<(Itinerary, ItinerarySegment)>.NotFound(
                "Segment not found for this itinerary.");

        return Result<(Itinerary, ItinerarySegment)>.Success((itinerary, segment));
    }

    private async Task<Result<Itinerary>> LoadForReadAsync(
        Guid id,
        string? authenticatedEditorId,
        CancellationToken cancellationToken)
    {
        var itinerary = await _repository.GetByIdAsync(id, cancellationToken);
        if (itinerary == null)
            return Result<Itinerary>.NotFound("Itinerary not found.");

        if (itinerary.Status == ItineraryStatus.Draft &&
            !IsAuthorizedEditor(itinerary, authenticatedEditorId ?? string.Empty))
        {
            return Result<Itinerary>.Forbidden(
                "You are not authorized to access this itinerary.");
        }

        return Result<Itinerary>.Success(itinerary);
    }

    private async Task<Result<Itinerary>> LoadForEditorAsync(
        Guid id,
        string authenticatedEditorId,
        string forbiddenMessage,
        CancellationToken cancellationToken)
    {
        var itinerary = await _repository.GetByIdAsync(id, cancellationToken);
        if (itinerary == null)
            return Result<Itinerary>.NotFound("Itinerary not found.");

        if (!IsAuthorizedEditor(itinerary, authenticatedEditorId))
            return Result<Itinerary>.Forbidden(forbiddenMessage);

        return Result<Itinerary>.Success(itinerary);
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

    private static ItinerarySegmentDetailResponse MapDetailedSegment(
        Itinerary itinerary,
        ItinerarySegment segment)
    {
        var stopsById = itinerary.Stops.ToDictionary(s => s.Id, s => s.Name);

        return new ItinerarySegmentDetailResponse(
            segment.Id,
            segment.ItineraryId,
            segment.Position,
            segment.FromStopId,
            stopsById.TryGetValue(segment.FromStopId, out var fromName) ? fromName : string.Empty,
            segment.ToStopId,
            stopsById.TryGetValue(segment.ToStopId, out var toName) ? toName : string.Empty,
            segment.IsRankingEnabled);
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
                stopsById.TryGetValue(segment.ToStopId, out var toName) ? toName : string.Empty,
                segment.IsRankingEnabled))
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
