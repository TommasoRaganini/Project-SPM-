using Application.DTOs.Requests;
using Application.DTOs.Responses;
using Application.Interfaces;
using Domain.Common;
using Domain.Entities;
using Domain.States;

namespace Application.Services;

public class ExperiencePackageService : IExperiencePackageService
{
    private readonly IItineraryRepository _itineraryRepository;
    private readonly IExperienceProposalRepository _proposalRepository;
    private readonly IExperiencePackageRepository _packageRepository;
    private readonly TimeProvider _clock;

    public ExperiencePackageService(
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

    public async Task<Result<ExperiencePackageResponse>> CreatePackageAsync(
        Guid itineraryId,
        Guid segmentId,
        CreateExperiencePackageRequest? request,
        string authenticatedOperatorId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(authenticatedOperatorId))
            return Result<ExperiencePackageResponse>.Forbidden(
                "Authentication as an economic operator is required.");

        if (request == null)
            return Result<ExperiencePackageResponse>.Failure("Package payload is required.");

        var itinerary = await _itineraryRepository.GetByIdWithSegmentsAsync(itineraryId, cancellationToken);
        if (itinerary == null)
            return Result<ExperiencePackageResponse>.NotFound("Itinerary not found.");

        var operatorId = authenticatedOperatorId.Trim();
        var targetCheck = itinerary.ValidateProposalSubmission(segmentId);
        if (targetCheck.IsFailure)
            return Result<ExperiencePackageResponse>.Failure(targetCheck.ErrorType, targetCheck.Errors);

        var proposals = await _proposalRepository.GetByItineraryAsync(itineraryId, cancellationToken);
        var resolvedResult = ExperiencePackage.ResolveProposalsForPackage(
            request.ExperienceProposalIds, proposals, itinerary.Id, segmentId, operatorId);
        if (resolvedResult.IsFailure)
            return Result<ExperiencePackageResponse>.Failure(resolvedResult.ErrorType, resolvedResult.Errors);

        var createResult = ExperiencePackage.Create(
            itinerary.Id,
            segmentId,
            operatorId,
            request.Name,
            request.Price,
            resolvedResult.Value!,
            _clock.GetUtcNow().UtcDateTime);

        if (createResult.IsFailure)
            return Result<ExperiencePackageResponse>.Failure(createResult.ErrorType, createResult.Errors);

        var package = createResult.Value!;
        var includedIds = package.CurrentVersion.Items.Select(i => i.ProposalId).ToList();

        await _packageRepository.AddAsync(package, cancellationToken);

        var saveOutcome = await _packageRepository.TrySaveAsync(
            itinerary.Id,
            package.SegmentId,
            operatorId,
            includedIds,
            package.CurrentVersion.Price,
            cancellationToken);

        if (saveOutcome == PackageSaveOutcome.ParticipationClosed)
            return Result<ExperiencePackageResponse>.Failure(ClosedParticipationState.ClosedProposalRejectionMessage);

        if (saveOutcome == PackageSaveOutcome.IncludedProposalsChanged)
            return Result<ExperiencePackageResponse>.Conflict(
                "One or more included experiences changed status or price. Reload and try again.");

        return Result<ExperiencePackageResponse>.Success(
            ExperiencePackageResponse.FromEntity(package, proposals));
    }

    public async Task<Result<IReadOnlyList<ExperiencePackageResponse>>> GetOperatorPackagesAsync(
        Guid itineraryId,
        string authenticatedOperatorId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(authenticatedOperatorId))
            return Result<IReadOnlyList<ExperiencePackageResponse>>.Forbidden(
                "Authentication as an economic operator is required.");

        var itinerary = await _itineraryRepository.GetByIdWithSegmentsAsync(itineraryId, cancellationToken);
        if (itinerary == null)
            return Result<IReadOnlyList<ExperiencePackageResponse>>.NotFound("Itinerary not found.");

        var packages = await _packageRepository.GetByOperatorAsync(itineraryId, authenticatedOperatorId, cancellationToken);
        var proposals = await _proposalRepository.GetByItineraryAsync(itineraryId, cancellationToken);

        var result = packages
            .OrderBy(p => p.CreatedAtUtc)
            .ThenBy(p => p.Id)
            .Select(p => ExperiencePackageResponse.FromEntity(p, proposals))
            .ToList();

        return Result<IReadOnlyList<ExperiencePackageResponse>>.Success(result);
    }

    public async Task<Result<ExperiencePackageResponse>> GetOperatorPackageByIdAsync(
        Guid itineraryId,
        Guid packageId,
        string authenticatedOperatorId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(authenticatedOperatorId))
            return Result<ExperiencePackageResponse>.Forbidden(
                "Authentication as an economic operator is required.");

        var itinerary = await _itineraryRepository.GetByIdWithSegmentsAsync(itineraryId, cancellationToken);
        if (itinerary == null)
            return Result<ExperiencePackageResponse>.NotFound("Itinerary not found.");

        var package = await _packageRepository.GetByIdAsync(itineraryId, packageId, cancellationToken);
        if (package == null)
            return Result<ExperiencePackageResponse>.NotFound("Package not found.");

        if (!package.IsOwnedBy(authenticatedOperatorId))
            return Result<ExperiencePackageResponse>.Forbidden("Only the owning operator can access this package.");

        var proposals = await _proposalRepository.GetByItineraryAsync(itineraryId, cancellationToken);

        return Result<ExperiencePackageResponse>.Success(
            ExperiencePackageResponse.FromEntity(package, proposals));
    }

    public async Task<Result<ExperiencePackageResponse>> UpdatePendingPackageAsync(
        Guid itineraryId,
        Guid packageId,
        UpdateExperiencePackageRequest? request,
        string authenticatedOperatorId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(authenticatedOperatorId))
            return Result<ExperiencePackageResponse>.Forbidden(
                "Authentication as an economic operator is required.");

        if (request == null)
            return Result<ExperiencePackageResponse>.Failure("Package payload is required.");

        var itinerary = await _itineraryRepository.GetByIdWithSegmentsAsync(itineraryId, cancellationToken);
        if (itinerary == null)
            return Result<ExperiencePackageResponse>.NotFound("Itinerary not found.");

        var package = await _packageRepository.GetByIdAsync(itineraryId, packageId, cancellationToken);
        if (package == null)
            return Result<ExperiencePackageResponse>.NotFound("Package not found.");

        var operatorId = authenticatedOperatorId.Trim();
        if (!package.IsOwnedBy(operatorId))
            return Result<ExperiencePackageResponse>.Forbidden("Only the owning operator can modify this package.");

        var targetCheck = itinerary.ValidateProposalSubmission(package.SegmentId);
        if (targetCheck.IsFailure)
            return Result<ExperiencePackageResponse>.Failure(targetCheck.ErrorType, targetCheck.Errors);

        var proposals = await _proposalRepository.GetByItineraryAsync(itineraryId, cancellationToken);
        var resolvedResult = ExperiencePackage.ResolveProposalsForPackage(
            request.ExperienceProposalIds, proposals, itinerary.Id, package.SegmentId, operatorId);
        if (resolvedResult.IsFailure)
            return Result<ExperiencePackageResponse>.Failure(resolvedResult.ErrorType, resolvedResult.Errors);

        var updateResult = package.UpdatePendingVersion(request.Name, request.Price, resolvedResult.Value!);
        if (updateResult.IsFailure)
            return Result<ExperiencePackageResponse>.Failure(updateResult.ErrorType, updateResult.Errors);

        var includedIds = package.CurrentVersion.Items.Select(i => i.ProposalId).ToList();

        var saveOutcome = await _packageRepository.TrySaveAsync(
            itinerary.Id,
            package.SegmentId,
            operatorId,
            includedIds,
            package.CurrentVersion.Price,
            cancellationToken);

        if (saveOutcome == PackageSaveOutcome.ParticipationClosed)
            return Result<ExperiencePackageResponse>.Failure(ClosedParticipationState.ClosedProposalRejectionMessage);

        if (saveOutcome == PackageSaveOutcome.IncludedProposalsChanged)
            return Result<ExperiencePackageResponse>.Conflict(
                "One or more included experiences changed status or price. Reload and try again.");

        return Result<ExperiencePackageResponse>.Success(
            ExperiencePackageResponse.FromEntity(package, proposals));
    }

    public async Task<Result<ExperiencePackageResponse>> DeletePackageAsync(
        Guid itineraryId,
        Guid packageId,
        string authenticatedOperatorId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(authenticatedOperatorId))
            return Result<ExperiencePackageResponse>.Forbidden(
                "Authentication as an economic operator is required.");

        var itinerary = await _itineraryRepository.GetByIdWithSegmentsAsync(itineraryId, cancellationToken);
        if (itinerary == null)
            return Result<ExperiencePackageResponse>.NotFound("Itinerary not found.");

        var package = await _packageRepository.GetByIdAsync(itineraryId, packageId, cancellationToken);
        if (package == null)
            return Result<ExperiencePackageResponse>.NotFound("Package not found.");

        var withdrawResult = package.Withdraw(authenticatedOperatorId.Trim(), _clock.GetUtcNow().UtcDateTime);
        if (withdrawResult.IsFailure)
            return Result<ExperiencePackageResponse>.Failure(withdrawResult.ErrorType, withdrawResult.Errors);

        await _packageRepository.SaveChangesAsync(cancellationToken);

        var proposals = await _proposalRepository.GetByItineraryAsync(itineraryId, cancellationToken);
        return Result<ExperiencePackageResponse>.Success(
            ExperiencePackageResponse.FromEntity(withdrawResult.Value!, proposals));
    }

    public async Task<Result<ExperiencePackageResponse>> RequestModificationAsync(
        Guid itineraryId,
        Guid packageId,
        ModifyExperiencePackageRequest? request,
        string authenticatedOperatorId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(authenticatedOperatorId))
            return Result<ExperiencePackageResponse>.Forbidden(
                "Authentication as an economic operator is required.");

        if (request == null)
            return Result<ExperiencePackageResponse>.Failure("Modification payload is required.");

        var itinerary = await _itineraryRepository.GetByIdWithSegmentsAsync(itineraryId, cancellationToken);
        if (itinerary == null)
            return Result<ExperiencePackageResponse>.NotFound("Itinerary not found.");

        var package = await _packageRepository.GetByIdAsync(itineraryId, packageId, cancellationToken);
        if (package == null)
            return Result<ExperiencePackageResponse>.NotFound("Package not found.");

        var operatorId = authenticatedOperatorId.Trim();
        if (!package.IsOwnedBy(operatorId))
            return Result<ExperiencePackageResponse>.Forbidden("Only the owning operator can modify this package.");

        var targetCheck = itinerary.ValidateProposalSubmission(package.SegmentId);
        if (targetCheck.IsFailure)
            return Result<ExperiencePackageResponse>.Failure(targetCheck.ErrorType, targetCheck.Errors);

        var proposals = await _proposalRepository.GetByItineraryAsync(itineraryId, cancellationToken);

        IReadOnlyList<ExperienceProposal>? resolvedProposals = null;
        if (request.ExperienceProposalIds != null)
        {
            var resolvedResult = ExperiencePackage.ResolveProposalsForPackage(
                request.ExperienceProposalIds, proposals, itinerary.Id, package.SegmentId, operatorId);
            if (resolvedResult.IsFailure)
                return Result<ExperiencePackageResponse>.Failure(resolvedResult.ErrorType, resolvedResult.Errors);
            resolvedProposals = resolvedResult.Value!;
        }

        var modificationResult = package.RequestModification(
            request.Name,
            request.Price,
            resolvedProposals,
            proposals,
            _clock.GetUtcNow().UtcDateTime);

        if (modificationResult.IsFailure)
            return Result<ExperiencePackageResponse>.Failure(modificationResult.ErrorType, modificationResult.Errors);

        var pending = package.PendingVersion!;
        var includedIds = pending.Items.Select(i => i.ProposalId).ToList();

        var saveOutcome = await _packageRepository.TrySaveModificationAsync(
            itinerary.Id,
            package.Id,
            pending.VersionNumber,
            package.SegmentId,
            operatorId,
            includedIds,
            pending.Price,
            cancellationToken);

        if (saveOutcome == PackageSaveOutcome.ParticipationClosed)
            return Result<ExperiencePackageResponse>.Failure(ClosedParticipationState.ClosedProposalRejectionMessage);

        if (saveOutcome == PackageSaveOutcome.PendingModificationAlreadyExists)
            return Result<ExperiencePackageResponse>.Conflict(
                "A modification is already pending approval for this package. Only one modification can be pending at a time.");

        if (saveOutcome == PackageSaveOutcome.PackageStateChanged)
            return Result<ExperiencePackageResponse>.Conflict(
                "Package changed during this request. Reload the package and try again.");

        if (saveOutcome == PackageSaveOutcome.IncludedProposalsChanged)
            return Result<ExperiencePackageResponse>.Conflict(
                "One or more included experiences changed status or price. Reload and try again.");

        return Result<ExperiencePackageResponse>.Success(
            ExperiencePackageResponse.FromEntity(package, proposals));
    }

    public async Task<Result<IReadOnlyList<ExperiencePackageResponse>>> GetPackagesForModerationAsync(
        Guid itineraryId,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default)
    {
        var itinerary = await _itineraryRepository.GetByIdWithSegmentsAsync(itineraryId, cancellationToken);
        if (itinerary == null)
            return Result<IReadOnlyList<ExperiencePackageResponse>>.NotFound("Itinerary not found.");

        if (!itinerary.IsResponsibleEditor(authenticatedEditorId))
        {
            return Result<IReadOnlyList<ExperiencePackageResponse>>.Forbidden(
                "You are not authorized to moderate packages for this itinerary.");
        }

        var packages = await _packageRepository.GetByItineraryAsync(itineraryId, cancellationToken);
        var proposals = await _proposalRepository.GetByItineraryAsync(itineraryId, cancellationToken);

        var result = packages
            .OrderBy(p => p.CreatedAtUtc)
            .ThenBy(p => p.Id)
            .Select(p => ExperiencePackageResponse.FromEntity(p, proposals))
            .ToList();

        return Result<IReadOnlyList<ExperiencePackageResponse>>.Success(result);
    }

    public async Task<Result<ExperiencePackageResponse>> ApprovePackageVersionAsync(
        Guid itineraryId,
        Guid packageId,
        Guid versionId,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default)
    {
        var itinerary = await _itineraryRepository.GetByIdWithSegmentsAsync(itineraryId, cancellationToken);
        if (itinerary == null)
            return Result<ExperiencePackageResponse>.NotFound("Itinerary not found.");

        if (!itinerary.IsResponsibleEditor(authenticatedEditorId))
        {
            return Result<ExperiencePackageResponse>.Forbidden(
                "You are not authorized to moderate packages for this itinerary.");
        }

        var package = await _packageRepository.GetByIdAsync(itineraryId, packageId, cancellationToken);
        if (package == null)
            return Result<ExperiencePackageResponse>.NotFound("Package not found.");

        var proposals = await _proposalRepository.GetByItineraryAsync(itineraryId, cancellationToken);
        var editorId = authenticatedEditorId.Trim();

        var validation = package.ValidatePendingVersionForApproval(versionId, editorId, proposals);
        if (validation.IsFailure)
            return Result<ExperiencePackageResponse>.Failure(validation.ErrorType, validation.Errors);

        var (pendingVersion, previousApproved) = validation.Value;
        var includedIds = pendingVersion.Items.Select(i => i.ProposalId).ToList();

        var saveOutcome = await _packageRepository.TryApproveVersionAsync(
            itinerary.Id,
            package.Id,
            package.SegmentId,
            package.OperatorId,
            includedIds,
            pendingVersion.Price,
            package,
            pendingVersion,
            previousApproved,
            editorId,
            cancellationToken);

        if (saveOutcome == PackageSaveOutcome.PackageStateChanged)
            return Result<ExperiencePackageResponse>.Conflict(
                "Package changed during this request. Reload the package and try again.");

        if (saveOutcome == PackageSaveOutcome.IncludedProposalsChanged)
            return Result<ExperiencePackageResponse>.Conflict(
                "One or more included experiences changed status or price. Reload and try again.");

        return Result<ExperiencePackageResponse>.Success(
            ExperiencePackageResponse.FromEntity(package, proposals));
    }

    public async Task<Result<ExperiencePackageResponse>> RejectPackageVersionAsync(
        Guid itineraryId,
        Guid packageId,
        Guid versionId,
        RejectPackageVersionRequest? request,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default)
    {
        var itinerary = await _itineraryRepository.GetByIdWithSegmentsAsync(itineraryId, cancellationToken);
        if (itinerary == null)
            return Result<ExperiencePackageResponse>.NotFound("Itinerary not found.");

        if (!itinerary.IsResponsibleEditor(authenticatedEditorId))
        {
            return Result<ExperiencePackageResponse>.Forbidden(
                "You are not authorized to moderate packages for this itinerary.");
        }

        var package = await _packageRepository.GetByIdAsync(itineraryId, packageId, cancellationToken);
        if (package == null)
            return Result<ExperiencePackageResponse>.NotFound("Package not found.");

        var rejectResult = package.RejectVersion(
            versionId,
            authenticatedEditorId.Trim(),
            request?.Reason,
            _clock.GetUtcNow().UtcDateTime);
        if (rejectResult.IsFailure)
            return Result<ExperiencePackageResponse>.Failure(rejectResult.ErrorType, rejectResult.Errors);

        await _packageRepository.SaveChangesAsync(cancellationToken);

        var proposals = await _proposalRepository.GetByItineraryAsync(itineraryId, cancellationToken);
        return Result<ExperiencePackageResponse>.Success(
            ExperiencePackageResponse.FromEntity(package, proposals));
    }
}
