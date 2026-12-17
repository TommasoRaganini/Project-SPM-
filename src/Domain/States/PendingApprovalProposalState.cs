namespace Domain.States;

public class PendingApprovalProposalState : IProposalState
{
    public IProposalState OnPriceChanged() => this;
    public ProposalStatus Status => ProposalStatus.PendingApproval;
    public bool IsSelectableByTourist => false;
    public bool CanBeModifiedByOperator => true;
    public bool CanBeEvaluatedByEditor => true;
    public bool CanBeCopiedByOperator => true;
}

