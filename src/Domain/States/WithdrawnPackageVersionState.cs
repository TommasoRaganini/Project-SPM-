namespace Domain.States;

public class WithdrawnPackageVersionState : IPackageVersionState
{
    public PackageVersionStatus Status => PackageVersionStatus.Withdrawn;
    public bool IsActiveForTourists => false;
    public bool CanBeEditedInPlace => false;
    public bool CanCreateModificationVersion => false;
    public bool CanBeEvaluatedByEditor => false;
    public bool CanBeWithdrawnByOperator => false;
}

