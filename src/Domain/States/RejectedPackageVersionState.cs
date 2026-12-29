namespace Domain.States;

public class RejectedPackageVersionState : IPackageVersionState
{
    public PackageVersionStatus Status => PackageVersionStatus.Rejected;
    public bool IsActiveForTourists => false;
    public bool CanBeEditedInPlace => false;
    public bool CanCreateModificationVersion => false;
    public bool CanBeEvaluatedByEditor => false;
    public bool CanBeWithdrawnByOperator => true;
}

