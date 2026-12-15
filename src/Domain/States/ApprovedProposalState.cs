namespace Domain.States;

public class ApprovedProposalState : IProposalState
{
    public IProposalState OnPriceChanged() => new PendingApprovalProposalState();
    public ProposalStatus Status => ProposalStatus.Approved;
    public bool IsSelectableByTourist => true;
    public bool CanBeModifiedByOperator => true;
    public bool CanBeEvaluatedByEditor => false;
    public bool CanBeCopiedByOperator => true;
}

