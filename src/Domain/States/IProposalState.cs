namespace Domain.States;

public interface IProposalState
{
    IProposalState OnPriceChanged();
    ProposalStatus Status { get; }
    bool IsSelectableByTourist { get; }
    bool CanBeModifiedByOperator { get; }
    bool CanBeEvaluatedByEditor { get; }
    bool CanBeCopiedByOperator { get; }
}

