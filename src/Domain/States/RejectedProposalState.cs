namespace Domain.States;

public class RejectedProposalState : IProposalState
{
    public IProposalState OnPriceChanged() => this;
    public ProposalStatus Status => ProposalStatus.Rejected;
    public bool IsSelectableByTourist => false;
    public bool CanBeModifiedByOperator => false;
    public bool CanBeEvaluatedByEditor => false;
    public bool CanBeCopiedByOperator => true;
}

