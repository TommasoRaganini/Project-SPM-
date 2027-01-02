
using Domain.Common;
using Domain.States;

namespace Domain.Entities;

/// <summary>
/// Represents an optional experience proposed by an economic operator for a specific segment of an itinerary.
/// </summary>
public class ExperienceProposal
{
    public const int MaxOperatorIdLength = 100;
    public const int MaxTitleLength = 200;
    public const int MaxDescriptionLength = 2000;

    public Guid Id { get; private set; }
    public Guid ItineraryId { get; private set; }
    public Guid SegmentId { get; private set; }
    public string OperatorId { get; private set; } = string.Empty;
    public string Title { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public double Latitude { get; private set; }
    public double Longitude { get; private set; }
    public ExperiencePricingType PricingType { get; private set; }
    public decimal Price { get; private set; }
    public int? DurationMinutes { get; private set; }

    // US11 AC03: null means no deadline; zero means the start of the experience.
    public int? CancellationDeadlineHours { get; private set; }

    public Guid? SourceProposalId { get; private set; }
    public DateTime? CopiedAtUtc { get; private set; }

    public ProposalStatus Status { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    // US14 AC03: records when the proposal was approved.
    public DateTime? ApprovedAtUtc { get; private set; }

    private readonly List<ExperienceTimeSlot> _timeSlots = new();
    public IReadOnlyCollection<ExperienceTimeSlot> TimeSlots => _timeSlots.AsReadOnly();

    private IProposalState _state = null!;
    public IProposalState State => _state ??= CreateState(Status);

    // Private constructor for EF Core materialization
    private ExperienceProposal()
    {
    }

    public static Result<ExperienceProposal> Create(
        Guid itineraryId,
        Guid segmentId,
        string? operatorId,
        string? title,
        string? description,
        double latitude,
        double longitude,
        ExperiencePricingType? pricingType = ExperiencePricingType.Free,
        decimal? price = null,
        int? durationMinutes = null,
        Guid? sourceProposalId = null,
        DateTime? copiedAtUtc = null,
        DateTime? createdAtUtc = null,
        IReadOnlyList<ExperienceTimeSlot>? timeSlots = null,
        int? cancellationDeadlineHours = null)
    {
        var errors = new List<string>();

        if (itineraryId == Guid.Empty)
            errors.Add("Itinerary identifier is required.");

        if (segmentId == Guid.Empty)
            errors.Add("Associated segment identifier is required.");

        if (string.IsNullOrWhiteSpace(operatorId))
            errors.Add("Operator identifier is required.");
        else if (operatorId.Trim().Length > MaxOperatorIdLength)
            errors.Add($"Operator identifier cannot exceed {MaxOperatorIdLength} characters.");

        if (string.IsNullOrWhiteSpace(title))
            errors.Add("Proposal title is required.");
        else if (title.Trim().Length > MaxTitleLength)
            errors.Add($"Proposal title cannot exceed {MaxTitleLength} characters.");

        if (string.IsNullOrWhiteSpace(description))
            errors.Add("Proposal description is required.");
        else if (description.Trim().Length > MaxDescriptionLength)
            errors.Add($"Proposal description cannot exceed {MaxDescriptionLength} characters.");

        var coordinates = GeoCoordinates.Create(latitude, longitude);
        if (coordinates.IsFailure)
            errors.AddRange(coordinates.Errors);

        var pricing = ValidatePrice(pricingType, price);
        if (pricing.IsFailure)
            errors.AddRange(pricing.Errors);

        // AC05: Adjacent intervals are valid, overlapping intervals on the same day are not.
        if (timeSlots != null)
        {
            ExperienceTimeSlot? previous = null;
            foreach (var slot in timeSlots.OrderBy(s => s.Day).ThenBy(s => s.StartTime))
            {
                if (previous?.Day == slot.Day && previous.EndTime > slot.StartTime)
                {
                    errors.Add($"Time slots overlap on {slot.Day}.");
                    break;
                }

                previous = slot;
            }
        }

        if (durationMinutes.HasValue && durationMinutes.Value <= 0)
            errors.Add("Duration in minutes must be a positive integer greater than zero.");

        var deadline = ValidateCancellationDeadline(cancellationDeadlineHours);
        if (deadline.IsFailure)
            errors.AddRange(deadline.Errors);

        if (errors.Count > 0)
            return Result<ExperienceProposal>.Failure(errors);

        var proposal = new ExperienceProposal
        {
            Id = Guid.NewGuid(),
            ItineraryId = itineraryId,
            SegmentId = segmentId,
            OperatorId = operatorId!.Trim(),
            Title = title!.Trim(),
            Description = description!.Trim(),
            Latitude = latitude,
            Longitude = longitude,
            PricingType = pricingType!.Value,
            Price = pricing.Value,
            DurationMinutes = durationMinutes,
            CancellationDeadlineHours = deadline.Value,
            SourceProposalId = sourceProposalId,
            CopiedAtUtc = copiedAtUtc,
            CreatedAtUtc = createdAtUtc ?? DateTime.UtcNow
        };

        if (timeSlots != null)
            proposal._timeSlots.AddRange(timeSlots);

        proposal.TransitionTo(new PendingApprovalProposalState());

        return Result<ExperienceProposal>.Success(proposal);
    }

    public bool IsOwnedBy(string? operatorId) =>
        !string.IsNullOrWhiteSpace(operatorId) &&
        string.Equals(OperatorId, operatorId.Trim(), StringComparison.Ordinal);

    /// <summary>
    /// US08 AC01, AC04: Check the source state and segment before validating the destination.
    /// </summary>
    public Result<ExperienceProposal> ValidateCopy(Guid targetSegmentId)
    {
        if (!State.CanBeCopiedByOperator)
            return Result<ExperienceProposal>.Failure("The proposal cannot be copied in its current state.");

        if (SegmentId == targetSegmentId)
            return Result<ExperienceProposal>.Failure(
                "A proposal cannot be copied to the same segment as the original proposal.");

        return Result<ExperienceProposal>.Success(this);
    }

    /// <summary>
    /// US07 AC10: An effective price change requires a new approval.
    /// </summary>
    public Result<ExperienceProposal> UpdatePrice(ExperiencePricingType? pricingType, decimal? price)
    {
        if (!State.CanBeModifiedByOperator)
            return Result<ExperienceProposal>.Failure("The proposal cannot be modified in its current state.");

        var pricing = ValidatePrice(pricingType, price);
        if (pricing.IsFailure)
            return Result<ExperienceProposal>.Failure(pricing.Errors);

        if (PricingType != pricingType || Price != pricing.Value)
        {
            PricingType = pricingType!.Value;
            Price = pricing.Value;
            TransitionTo(State.OnPriceChanged());
        }

        return Result<ExperienceProposal>.Success(this);
    }

    /// <summary>
    /// US11 AC01-AC04: Changing the cancellation deadline preserves the approval state.
    /// </summary>
    public Result<ExperienceProposal> UpdateCancellationDeadline(int? cancellationDeadlineHours)
    {
        if (!State.CanBeModifiedByOperator)
            return Result<ExperienceProposal>.Failure("The proposal cannot be modified in its current state.");

        var deadline = ValidateCancellationDeadline(cancellationDeadlineHours);
        if (deadline.IsFailure)
            return Result<ExperienceProposal>.Failure(deadline.Errors);

        CancellationDeadlineHours = deadline.Value;
        return Result<ExperienceProposal>.Success(this);
    }

    // US11 accepts any non-negative Int32 (0..int.MaxValue); calendar-range checks against a visit date belong to US12.
    private static Result<int?> ValidateCancellationDeadline(int? hours) =>
        hours < 0
            ? Result<int?>.Failure("CancellationDeadlineHours must be a non-negative integer.")
            : Result<int?>.Success(hours);

    private static Result<decimal> ValidatePrice(ExperiencePricingType? pricingType, decimal? price)
    {
        if (pricingType == ExperiencePricingType.Free)
            return Result<decimal>.Success(0m);

        if (pricingType != ExperiencePricingType.Paid)
            return Result<decimal>.Failure("PricingType must be either 'Free' or 'Paid'.");

        if (!PriceRules.IsPositive(price))
            return Result<decimal>.Failure("A positive numeric price in euros per person is required for a paid experience.");

        if (!PriceRules.IsWithinPrecision(price!.Value))
            return Result<decimal>.Failure("Price cannot exceed 99999999.99 euros or have more than two decimal places.");

        return Result<decimal>.Success(price.Value);
    }

    /// <summary>
    /// Transitions a PendingApproval proposal to Approved.
    /// US14 AC03: records the approval date for ranking tie-breaks.
    /// </summary>
    public Result<ExperienceProposal> Approve(DateTime? approvedAtUtc = null)
    {
        if (!State.CanBeEvaluatedByEditor)
            return Result<ExperienceProposal>.Failure(
                "Only proposals in PendingApproval status can be approved.");

        ApprovedAtUtc = approvedAtUtc ?? DateTime.UtcNow;
        TransitionTo(new ApprovedProposalState());

        return Result<ExperienceProposal>.Success(this);
    }

    /// <summary>
    /// Withdraws a PendingApproval or Approved proposal (US16 prerequisite for US10 AC07).
    /// </summary>
    public Result<ExperienceProposal> Withdraw()
    {
        if (Status == ProposalStatus.Withdrawn)
            return Result<ExperienceProposal>.Failure("The proposal has already been withdrawn.");

        if (Status == ProposalStatus.Rejected)
            return Result<ExperienceProposal>.Failure("A rejected proposal cannot be withdrawn.");

        TransitionTo(new WithdrawnProposalState());
        return Result<ExperienceProposal>.Success(this);
    }

    internal void TransitionTo(IProposalState newState)
    {
        _state = newState ?? throw new ArgumentNullException(nameof(newState));
        Status = newState.Status;
    }

    public void RestoreState()
    {
        _state = CreateState(Status);
    }

    private static IProposalState CreateState(ProposalStatus status) => status switch
    {
        ProposalStatus.PendingApproval => new PendingApprovalProposalState(),
        ProposalStatus.Approved => new ApprovedProposalState(),
        ProposalStatus.Rejected => new RejectedProposalState(),
        ProposalStatus.Withdrawn => new WithdrawnProposalState(),
        _ => new PendingApprovalProposalState()
    };
}
