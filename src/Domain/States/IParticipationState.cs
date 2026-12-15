using Domain.Common;

namespace Domain.States;

public interface IParticipationState
{
    ParticipationStatus Status { get; }
    bool CanAcceptProposals { get; }
    Result<IParticipationState> Open();
    Result<IParticipationState> Close();
    Result<bool> ValidateProposalSubmission();
}
