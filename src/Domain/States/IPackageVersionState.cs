namespace Domain.States;

public interface IPackageVersionState
{
    PackageVersionStatus Status { get; }
    bool IsActiveForTourists { get; }
    bool CanBeEditedInPlace { get; }
    bool CanCreateModificationVersion { get; }
    bool CanBeEvaluatedByEditor { get; }
    bool CanBeWithdrawnByOperator { get; }
}

