using Application.DTOs.Requests;
using Application.DTOs.Responses;
using Application.Interfaces;
using Domain.Common;
using Domain.States;

namespace Application.Services;

public class ExperiencePackageService : IExperiencePackageService
{
    private readonly IItineraryRepository _repository;

    public ExperiencePackageService(IItineraryRepository repository)
    {
        _repository = repository;
    }

    public async Task<Result<ExperiencePackageResponse>> CreatePackageAsync(
        Guid itineraryId,
        Guid segmentId,
        CreateExperiencePackageRequest? request,
        string authenticatedOperatorId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(authenticatedOperatorId))
            return Result<ExperiencePackageResponse>.Failure(
                "Authentication as an economic operator is required.");

        if (request == null)
            return Result<ExperiencePackageResponse>.Failure("Package payload is required.");

        var itinerary = await _repository.GetByIdAsync(itineraryId, cancellationToken);
        if (itinerary == null)
            return Result<ExperiencePackageResponse>.Failure("Itinerary not found.");

        var operatorId = authenticatedOperatorId.Trim();
        var createResult = itinerary.CreatePackage(
            segmentId,
            operatorId,
            request.Name,
            request.Price,
            request.ExperienceProposalIds);

        if (createResult.IsFailure)
            return Result<ExperiencePackageResponse>.Failure(createResult.Errors);

        var package = createResult.Value!;
        var includedIds = package.CurrentVersion.Items.Select(i => i.ProposalId).ToList();

        var saveOutcome = await _repository.TrySavePackageAsync(
            itinerary.Id,
            package.SegmentId,
            operatorId,
            includedIds,
            package.CurrentVersion.Price,
            cancellationToken);

        if (saveOutcome == PackageSaveOutcome.ParticipationClosed)
            return Result<ExperiencePackageResponse>.Failure(ClosedParticipationState.ClosedProposalRejectionMessage);

        if (saveOutcome == PackageSaveOutcome.IncludedProposalsChanged)
            return Result<ExperiencePackageResponse>.Failure(
                "One or more included experiences changed status or price. Reload and try again.");

        return Result<ExperiencePackageResponse>.Success(
            ExperiencePackageResponse.FromEntity(package, itinerary.Proposals));
    }

    public async Task<Result<IReadOnlyList<ExperiencePackageResponse>>> GetOperatorPackagesAsync(
        Guid itineraryId,
        string authenticatedOperatorId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(authenticatedOperatorId))
            return Result<IReadOnlyList<ExperiencePackageResponse>>.Failure(
                "Authentication as an economic operator is required.");

        var itinerary = await _repository.GetByIdAsync(itineraryId, cancellationToken);
        if (itinerary == null)
            return Result<IReadOnlyList<ExperiencePackageResponse>>.Failure("Itinerary not found.");

        var packages = itinerary.GetPackagesForOperator(authenticatedOperatorId)
            .Select(p => ExperiencePackageResponse.FromEntity(p, itinerary.Proposals))
            .ToList();

        return Result<IReadOnlyList<ExperiencePackageResponse>>.Success(packages);
    }

    public async Task<Result<ExperiencePackageResponse>> GetOperatorPackageByIdAsync(
        Guid itineraryId,
        Guid packageId,
        string authenticatedOperatorId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(authenticatedOperatorId))
            return Result<ExperiencePackageResponse>.Failure(
                "Authentication as an economic operator is required.");

        var itinerary = await _repository.GetByIdAsync(itineraryId, cancellationToken);
        if (itinerary == null)
            return Result<ExperiencePackageResponse>.Failure("Itinerary not found.");

        var package = itinerary.Packages.FirstOrDefault(p => p.Id == packageId);
        if (package == null)
            return Result<ExperiencePackageResponse>.Failure("Package not found.");

        if (!string.Equals(package.OperatorId, authenticatedOperatorId.Trim(), StringComparison.Ordinal))
            return Result<ExperiencePackageResponse>.Failure("Only the owning operator can access this package.");

        return Result<ExperiencePackageResponse>.Success(
            ExperiencePackageResponse.FromEntity(package, itinerary.Proposals));
    }

    public async Task<Result<ExperiencePackageResponse>> UpdatePendingPackageAsync(
        Guid itineraryId,
        Guid packageId,
        UpdateExperiencePackageRequest? request,
        string authenticatedOperatorId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(authenticatedOperatorId))
            return Result<ExperiencePackageResponse>.Failure(
                "Authentication as an economic operator is required.");

        if (request == null)
            return Result<ExperiencePackageResponse>.Failure("Package payload is required.");

        var itinerary = await _repository.GetByIdAsync(itineraryId, cancellationToken);
        if (itinerary == null)
            return Result<ExperiencePackageResponse>.Failure("Itinerary not found.");

        var operatorId = authenticatedOperatorId.Trim();
        var updateResult = itinerary.UpdatePendingPackage(
            packageId,
            operatorId,
            request.Name,
            request.Price,
            request.ExperienceProposalIds);

        if (updateResult.IsFailure)
            return Result<ExperiencePackageResponse>.Failure(updateResult.Errors);

        var package = updateResult.Value!;
        var includedIds = package.CurrentVersion.Items.Select(i => i.ProposalId).ToList();

        var saveOutcome = await _repository.TrySavePackageAsync(
            itinerary.Id,
            package.SegmentId,
            operatorId,
            includedIds,
            package.CurrentVersion.Price,
            cancellationToken);

        if (saveOutcome == PackageSaveOutcome.ParticipationClosed)
            return Result<ExperiencePackageResponse>.Failure(ClosedParticipationState.ClosedProposalRejectionMessage);

        if (saveOutcome == PackageSaveOutcome.IncludedProposalsChanged)
            return Result<ExperiencePackageResponse>.Failure(
                "One or more included experiences changed status or price. Reload and try again.");

        return Result<ExperiencePackageResponse>.Success(
            ExperiencePackageResponse.FromEntity(package, itinerary.Proposals));
    }

    public async Task<Result<ExperiencePackageResponse>> DeletePackageAsync(
        Guid itineraryId,
        Guid packageId,
        string authenticatedOperatorId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(authenticatedOperatorId))
            return Result<ExperiencePackageResponse>.Failure(
                "Authentication as an economic operator is required.");

        var itinerary = await _repository.GetByIdAsync(itineraryId, cancellationToken);
        if (itinerary == null)
            return Result<ExperiencePackageResponse>.Failure("Itinerary not found.");

        var withdrawResult = itinerary.WithdrawPackage(packageId, authenticatedOperatorId.Trim());
        if (withdrawResult.IsFailure)
            return Result<ExperiencePackageResponse>.Failure(withdrawResult.Errors);

        await _repository.SaveChangesAsync(cancellationToken);

        return Result<ExperiencePackageResponse>.Success(
            ExperiencePackageResponse.FromEntity(withdrawResult.Value!, itinerary.Proposals));
    }

    public async Task<Result<ExperiencePackageResponse>> RequestModificationAsync(
        Guid itineraryId,
        Guid packageId,
        ModifyExperiencePackageRequest? request,
        string authenticatedOperatorId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(authenticatedOperatorId))
            return Result<ExperiencePackageResponse>.Failure(
                "Authentication as an economic operator is required.");

        if (request == null)
            return Result<ExperiencePackageResponse>.Failure("Modification payload is required.");

        var itinerary = await _repository.GetByIdAsync(itineraryId, cancellationToken);
        if (itinerary == null)
            return Result<ExperiencePackageResponse>.Failure("Itinerary not found.");

        var operatorId = authenticatedOperatorId.Trim();
        var modificationResult = itinerary.RequestPackageModification(
            packageId,
            operatorId,
            request.Name,
            request.Price,
            request.ExperienceProposalIds);

        if (modificationResult.IsFailure)
            return Result<ExperiencePackageResponse>.Failure(modificationResult.Errors);

        var package = modificationResult.Value!;
        var pending = package.PendingVersion!;
        var includedIds = pending.Items.Select(i => i.ProposalId).ToList();

        var saveOutcome = await _repository.TrySavePackageModificationAsync(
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
            return Result<ExperiencePackageResponse>.Failure(
                "A modification is already pending approval for this package. Only one modification can be pending at a time.");

        if (saveOutcome == PackageSaveOutcome.PackageStateChanged)
            return Result<ExperiencePackageResponse>.Failure(
                "Package changed during this request. Reload the package and try again.");

        if (saveOutcome == PackageSaveOutcome.IncludedProposalsChanged)
            return Result<ExperiencePackageResponse>.Failure(
                "One or more included experiences changed status or price. Reload and try again.");

        return Result<ExperiencePackageResponse>.Success(
            ExperiencePackageResponse.FromEntity(package, itinerary.Proposals));
    }

    public async Task<Result<IReadOnlyList<ExperiencePackageResponse>>> GetPackagesForModerationAsync(
        Guid itineraryId,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default)
    {
        var itinerary = await _repository.GetByIdAsync(itineraryId, cancellationToken);
        if (itinerary == null)
            return Result<IReadOnlyList<ExperiencePackageResponse>>.Failure("Itinerary not found.");

        if (string.IsNullOrWhiteSpace(authenticatedEditorId) ||
            !string.Equals(itinerary.ResponsibleEditorId, authenticatedEditorId.Trim(), StringComparison.Ordinal))
        {
            return Result<IReadOnlyList<ExperiencePackageResponse>>.Failure(
                "You are not authorized to moderate packages for this itinerary.");
        }

        var packages = itinerary.Packages
            .OrderBy(p => p.CreatedAtUtc)
            .ThenBy(p => p.Id)
            .Select(p => ExperiencePackageResponse.FromEntity(p, itinerary.Proposals))
            .ToList();

        return Result<IReadOnlyList<ExperiencePackageResponse>>.Success(packages);
    }

    public async Task<Result<ExperiencePackageResponse>> ApprovePackageVersionAsync(
        Guid itineraryId,
        Guid packageId,
        Guid versionId,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default)
    {
        var itinerary = await _repository.GetByIdAsync(itineraryId, cancellationToken);
        if (itinerary == null)
            return Result<ExperiencePackageResponse>.Failure("Itinerary not found.");

        var validation = itinerary.ValidatePackageVersionApproval(packageId, versionId, authenticatedEditorId);
        if (validation.IsFailure)
            return Result<ExperiencePackageResponse>.Failure(validation.Errors);

        var (package, pendingVersion, previousApproved) = validation.Value;
        var includedIds = pendingVersion.Items.Select(i => i.ProposalId).ToList();
        var editorId = authenticatedEditorId.Trim();

        var saveOutcome = await _repository.TryApprovePackageVersionAsync(
            itinerary.Id,
            package.Id,
            package.SegmentId,
            package.OperatorId,
            includedIds,
            pendingVersion.Price,
            archivePrevious: previousApproved != null ? () => previousApproved.Archive() : null,
            approveNew: () =>
            {
                pendingVersion.Approve(editorId);
                package.ClearRequiresUpdate();
            },
            cancellationToken);

        if (saveOutcome == PackageSaveOutcome.PackageStateChanged)
            return Result<ExperiencePackageResponse>.Failure(
                "Package changed during this request. Reload the package and try again.");

        if (saveOutcome == PackageSaveOutcome.IncludedProposalsChanged)
            return Result<ExperiencePackageResponse>.Failure(
                "One or more included experiences changed status or price. Reload and try again.");

        return Result<ExperiencePackageResponse>.Success(
            ExperiencePackageResponse.FromEntity(package, itinerary.Proposals));
    }

    public async Task<Result<ExperiencePackageResponse>> RejectPackageVersionAsync(
        Guid itineraryId,
        Guid packageId,
        Guid versionId,
        RejectPackageVersionRequest? request,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default)
    {
        var itinerary = await _repository.GetByIdAsync(itineraryId, cancellationToken);
        if (itinerary == null)
            return Result<ExperiencePackageResponse>.Failure("Itinerary not found.");

        var rejectResult = itinerary.RejectPackageVersion(
            packageId,
            versionId,
            authenticatedEditorId,
            request?.Reason);

        if (rejectResult.IsFailure)
            return Result<ExperiencePackageResponse>.Failure(rejectResult.Errors);

        await _repository.SaveChangesAsync(cancellationToken);

        return Result<ExperiencePackageResponse>.Success(
            ExperiencePackageResponse.FromEntity(rejectResult.Value!, itinerary.Proposals));
    }
}

