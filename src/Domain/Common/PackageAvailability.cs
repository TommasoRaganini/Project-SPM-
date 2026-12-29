namespace Domain.Common;

public record PackageAvailability(
    bool IsSelectable,
    string? UnavailableReason,
    IReadOnlyList<Guid> UnavailableProposalIds);

