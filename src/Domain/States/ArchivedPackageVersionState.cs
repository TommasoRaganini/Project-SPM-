namespace Domain.States;

public class ArchivedPackageVersionState : IPackageVersionState
{
    public PackageVersionStatus Status => PackageVersionStatus.Archived;
    public bool IsActiveForTourists => false;
    public bool CanBeEditedInPlace => false;
    public bool CanCreateModificationVersion => false;
    public bool CanBeEvaluatedByEditor => false;
    public bool CanBeWithdrawnByOperator => false;
}

