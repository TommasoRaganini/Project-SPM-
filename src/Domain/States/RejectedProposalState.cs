namespace Domain.States;

public class RejectedProposalState : IProposalState
{
    public ProposalStatus Status => ProposalStatus.Rejected;
    public bool IsSelectableByTourist => false;
    public bool CanBeModifiedByOperator => false;
    public bool CanBeEvaluatedByEditor => false;
    public bool CanBeCopiedByOperator => true;
}

