namespace Domain.States;

public class PendingApprovalPackageVersionState : IPackageVersionState
{
    public PackageVersionStatus Status => PackageVersionStatus.PendingApproval;
    public bool IsActiveForTourists => false;
    public bool CanBeEditedInPlace => true;
    public bool CanCreateModificationVersion => false;
    public bool CanBeEvaluatedByEditor => true;
    public bool CanBeWithdrawnByOperator => true;
}

