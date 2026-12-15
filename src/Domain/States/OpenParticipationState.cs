using Domain.Common;

namespace Domain.States;

public class OpenParticipationState : IParticipationState
{
    public ParticipationStatus Status => ParticipationStatus.Open;
    public bool CanAcceptProposals => true;

    public Result<IParticipationState> Open() =>
        Result<IParticipationState>.Failure("Participation is already open.");

    public Result<IParticipationState> Close() =>
        Result<IParticipationState>.Success(new ClosedParticipationState());

    public Result<bool> ValidateProposalSubmission() =>
        Result<bool>.Success(true);
}
