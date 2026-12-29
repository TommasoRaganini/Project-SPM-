namespace Domain.States;

public class ApprovedPackageVersionState : IPackageVersionState
{
    public PackageVersionStatus Status => PackageVersionStatus.Approved;
    public bool IsActiveForTourists => true;
    public bool CanBeEditedInPlace => false;
    public bool CanCreateModificationVersion => true;
    public bool CanBeEvaluatedByEditor => false;
    public bool CanBeWithdrawnByOperator => true;
}

