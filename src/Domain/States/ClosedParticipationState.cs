using Domain.Common;

namespace Domain.States;

public class ClosedParticipationState : IParticipationState
{
    public const string ClosedProposalRejectionMessage =
        "Participation for this itinerary is closed. New experience proposals cannot be submitted.";

    public ParticipationStatus Status => ParticipationStatus.Closed;
    public bool CanAcceptProposals => false;

    public Result<IParticipationState> Open() =>
        Result<IParticipationState>.Success(new OpenParticipationState());

    public Result<IParticipationState> Close() =>
        Result<IParticipationState>.Failure("Participation is already closed.");

    public Result<bool> ValidateProposalSubmission() =>
        Result<bool>.Failure(ClosedProposalRejectionMessage);
}
