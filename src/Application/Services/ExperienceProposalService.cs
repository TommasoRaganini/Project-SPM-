using Application.DTOs.Requests;
using Application.DTOs.Responses;
using Application.Interfaces;
using Domain.Common;
using Domain.Entities;
using Domain.States;

namespace Application.Services;

public class ExperienceProposalService : IExperienceProposalService
{
    private readonly IItineraryRepository _itineraryRepository;
    private readonly IExperienceProposalRepository _proposalRepository;
    private readonly IExperiencePackageRepository _packageRepository;
    private readonly TimeProvider _clock;

    public ExperienceProposalService(
        IItineraryRepository itineraryRepository,
        IExperienceProposalRepository proposalRepository,
        IExperiencePackageRepository packageRepository,
        TimeProvider? clock = null)
    {
        _itineraryRepository = itineraryRepository;
        _proposalRepository = proposalRepository;
        _packageRepository = packageRepository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<Result<ExperienceProposalResponse>> SubmitProposalAsync(
        Guid itineraryId,
        Guid segmentId,
        SubmitExperienceProposalRequest request,
        string authenticatedOperatorId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(authenticatedOperatorId))
            return Result<ExperienceProposalResponse>.Forbidden(
                "Authentication as an economic operator is required to submit proposals.");

        var itinerary = await _itineraryRepository.GetByIdWithSegmentsAsync(itineraryId, cancellationToken);
        if (itinerary == null)
            return Result<ExperienceProposalResponse>.NotFound("Itinerary not found.");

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
            return Result<SubmitExperienceProposalRequest>.Failure(result.ErrorType, result.Errors);

        return Result<SubmitExperienceProposalRequest>.Success(
            new CopyExperienceProposalRequest().ApplyTo(result.Value!));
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
            return Result<ExperienceProposalResponse>.Failure(result.ErrorType, result.Errors);

        var original = result.Value!;
        var eligibility = original.ValidateCopy(targetSegmentId);
        if (eligibility.IsFailure)
            return Result<ExperienceProposalResponse>.Failure(eligibility.ErrorType, eligibility.Errors);

        var target = await _itineraryRepository.GetByIdWithSegmentsAsync(targetItineraryId, cancellationToken);
        if (target == null)
            return Result<ExperienceProposalResponse>.NotFound("Target itinerary not found.");

        var data = (request ?? new CopyExperienceProposalRequest()).ApplyTo(original);
        return await SubmitToSegmentAsync(target, targetSegmentId, data, original.OperatorId,
            cancellationToken, original.Id);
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
        var proposal = await _proposalRepository.GetByIdAsync(itineraryId, proposalId, cancellationToken);
        if (proposal == null)
            return Result<ExperienceProposalResponse>.NotFound("Proposal not found.");

        if (!proposal.IsOwnedBy(authenticatedOperatorId))
            return Result<ExperienceProposalResponse>.Forbidden("Only the proposal owner can change its price.");

        var wasApproved = proposal.Status == ProposalStatus.Approved;
        var result = proposal.UpdatePrice(ParsePricingType(request.PricingType), request.Price);
        if (result.IsFailure)
            return Result<ExperienceProposalResponse>.Failure(result.ErrorType, result.Errors);

        if (wasApproved && proposal.Status == ProposalStatus.PendingApproval)
        {
            var affectedPackages = await _packageRepository.GetActiveContainingProposalAsync(
                itineraryId, proposal.Id, cancellationToken);
            foreach (var package in affectedPackages)
            {
                package.MarkRequiresUpdate(
                    $"Included experience '{proposal.Title}' returned to PendingApproval. The package must be updated and re-approved before it can be selected again.");
            }
        }

        await _proposalRepository.SaveChangesAsync(cancellationToken);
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
            return Result<ExperienceProposalResponse>.Forbidden("Authenticated operator is required.");

        if (request == null)
            return Result<ExperienceProposalResponse>.Failure("Cancellation deadline payload is required.");

        var itinerary = await _itineraryRepository.GetByIdWithSegmentsAsync(itineraryId, cancellationToken);
        if (itinerary == null)
            return Result<ExperienceProposalResponse>.NotFound("Itinerary not found.");

        var proposal = await _proposalRepository.GetByIdAsync(itineraryId, proposalId, cancellationToken);
        if (proposal == null)
            return Result<ExperienceProposalResponse>.NotFound("Proposal not found.");

        if (!proposal.IsOwnedBy(authenticatedOperatorId))
            return Result<ExperienceProposalResponse>.Forbidden("Only the proposal owner can change its cancellation deadline.");

        var result = proposal.UpdateCancellationDeadline(request.CancellationDeadlineHours);
        if (result.IsFailure)
            return Result<ExperienceProposalResponse>.Failure(result.ErrorType, result.Errors);

        await _proposalRepository.SaveChangesAsync(cancellationToken);
        return Result<ExperienceProposalResponse>.Success(ExperienceProposalResponse.FromEntity(result.Value!));
    }

    public async Task<Result<ExperienceProposalResponse>> ApproveProposalAsync(
        Guid itineraryId,
        Guid proposalId,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default)
    {
        var itinerary = await _itineraryRepository.GetByIdWithSegmentsAsync(itineraryId, cancellationToken);
        if (itinerary == null)
            return Result<ExperienceProposalResponse>.NotFound("Itinerary not found.");

        if (!itinerary.IsResponsibleEditor(authenticatedEditorId))
        {
            return Result<ExperienceProposalResponse>.Forbidden(
                "You are not authorized to moderate proposals for this itinerary.");
        }

        var proposal = await _proposalRepository.GetByIdAsync(itineraryId, proposalId, cancellationToken);
        if (proposal == null)
            return Result<ExperienceProposalResponse>.NotFound("Proposal not found.");

        var approveResult = proposal.Approve(_clock.GetUtcNow().UtcDateTime);
        if (approveResult.IsFailure)
            return Result<ExperienceProposalResponse>.Failure(approveResult.ErrorType, approveResult.Errors);

        await _proposalRepository.SaveChangesAsync(cancellationToken);
        return Result<ExperienceProposalResponse>.Success(ExperienceProposalResponse.FromEntity(proposal));
    }

    public async Task<Result<ExperienceProposalResponse>> WithdrawProposalAsync(
        Guid itineraryId,
        Guid proposalId,
        string authenticatedOperatorId,
        CancellationToken cancellationToken = default)
    {
        var itinerary = await _itineraryRepository.GetByIdWithSegmentsAsync(itineraryId, cancellationToken);
        if (itinerary == null)
            return Result<ExperienceProposalResponse>.NotFound("Itinerary not found.");

        var proposal = await _proposalRepository.GetByIdAsync(itineraryId, proposalId, cancellationToken);
        if (proposal == null)
            return Result<ExperienceProposalResponse>.NotFound("Proposal not found.");

        if (!proposal.IsOwnedBy(authenticatedOperatorId))
            return Result<ExperienceProposalResponse>.Forbidden("Only the proposal owner can withdraw it.");

        var wasApproved = proposal.Status == ProposalStatus.Approved;
        var withdrawResult = proposal.Withdraw();
        if (withdrawResult.IsFailure)
            return Result<ExperienceProposalResponse>.Failure(withdrawResult.ErrorType, withdrawResult.Errors);

        if (wasApproved)
        {
            var affectedPackages = await _packageRepository.GetActiveContainingProposalAsync(
                itineraryId, proposal.Id, cancellationToken);
            foreach (var package in affectedPackages)
            {
                package.MarkRequiresUpdate(
                    $"Included experience '{proposal.Title}' was withdrawn. Update the package to make it selectable again.");
            }
        }

        await _proposalRepository.SaveChangesAsync(cancellationToken);
        return Result<ExperienceProposalResponse>.Success(
            ExperienceProposalResponse.FromEntity(withdrawResult.Value!));
    }

    private async Task<Result<ExperienceProposal>> GetCopySourceAsync(
        Guid sourceItineraryId,
        Guid proposalId,
        string authenticatedOperatorId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(authenticatedOperatorId))
            return Result<ExperienceProposal>.Forbidden("Authenticated operator is required.");

        var original = await _proposalRepository.GetByIdAsync(sourceItineraryId, proposalId, cancellationToken);
        if (original == null)
            return Result<ExperienceProposal>.NotFound("Source proposal not found.");

        if (!original.IsOwnedBy(authenticatedOperatorId))
            return Result<ExperienceProposal>.Forbidden("Only the proposal owner can copy it.");

        return Result<ExperienceProposal>.Success(original);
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
            return Result<ExperienceProposalResponse>.Failure(eligibility.ErrorType, eligibility.Errors);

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

        var proposalResult = ExperienceProposal.Create(
            itinerary.Id,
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
            copiedAtUtc: sourceProposalId.HasValue ? _clock.GetUtcNow().UtcDateTime : null,
            createdAtUtc: _clock.GetUtcNow().UtcDateTime,
            timeSlots: slots,
            cancellationDeadlineHours: request.CancellationDeadlineHours);

        if (proposalResult.IsFailure)
            return Result<ExperienceProposalResponse>.Failure(proposalResult.ErrorType, proposalResult.Errors);

        await _proposalRepository.AddAsync(proposalResult.Value!, cancellationToken);

        if (!await _proposalRepository.TrySaveWithOpenParticipationAsync(itinerary.Id, cancellationToken))
            return Result<ExperienceProposalResponse>.Failure(ClosedParticipationState.ClosedProposalRejectionMessage);

        return Result<ExperienceProposalResponse>.Success(
            ExperienceProposalResponse.FromEntity(proposalResult.Value!));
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
}
