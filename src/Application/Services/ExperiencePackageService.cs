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
}

