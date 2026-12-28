namespace Application.Interfaces;

public enum PackageSaveOutcome
{
    Saved = 0,
    ParticipationClosed = 1,
    IncludedProposalsChanged = 2,
    PendingModificationAlreadyExists = 3,
    PackageStateChanged = 4
}

