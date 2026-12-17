namespace Domain.States;

public class WithdrawnProposalState : IProposalState
{
    public IProposalState OnPriceChanged() => this;
    public ProposalStatus Status => ProposalStatus.Withdrawn;
    public bool IsSelectableByTourist => false;
    public bool CanBeModifiedByOperator => false;
    public bool CanBeEvaluatedByEditor => false;
    public bool CanBeCopiedByOperator => true;
}

