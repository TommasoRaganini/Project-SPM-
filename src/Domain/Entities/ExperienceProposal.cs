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
    public Guid? SourceProposalId { get; private set; }
    public DateTime? CopiedAtUtc { get; private set; }
    public ProposalStatus Status { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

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
        ExperiencePricingType pricingType = ExperiencePricingType.Free,
        decimal? price = null,
        int? durationMinutes = null,
        Guid? sourceProposalId = null,
        DateTime? copiedAtUtc = null,
        DateTime? createdAtUtc = null)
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

        if (double.IsNaN(latitude) || double.IsInfinity(latitude) || latitude < -90 || latitude > 90)
            errors.Add("Latitude must be between -90 and 90.");

        if (double.IsNaN(longitude) || double.IsInfinity(longitude) || longitude < -180 || longitude > 180)
            errors.Add("Longitude must be between -180 and 180.");

        if (!Enum.IsDefined(typeof(ExperiencePricingType), pricingType))
        {
            errors.Add("A valid pricing type (Free or Paid) is required.");
        }
        else if (pricingType == ExperiencePricingType.Paid)
        {
            if (!price.HasValue || price.Value <= 0m)
                errors.Add("A positive numeric price in euros per person is required for a paid experience.");
            else if (price.Value > 99_999_999.99m || decimal.Round(price.Value, 2) != price.Value)
                errors.Add("Price cannot exceed 99999999.99 euros or have more than two decimal places.");
        }

        if (durationMinutes.HasValue && durationMinutes.Value <= 0)
            errors.Add("Duration in minutes must be a positive integer greater than zero.");

        if (errors.Count > 0)
            return Result<ExperienceProposal>.Failure(errors);

        var normalizedPrice = pricingType == ExperiencePricingType.Free
            ? 0m
            : price!.Value;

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
            PricingType = pricingType,
            Price = normalizedPrice,
            DurationMinutes = durationMinutes,
            SourceProposalId = sourceProposalId,
            CopiedAtUtc = copiedAtUtc,
            CreatedAtUtc = createdAtUtc ?? DateTime.UtcNow
        };

        proposal.TransitionTo(new PendingApprovalProposalState());

        return Result<ExperienceProposal>.Success(proposal);
    }

    public void TransitionTo(IProposalState newState)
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

