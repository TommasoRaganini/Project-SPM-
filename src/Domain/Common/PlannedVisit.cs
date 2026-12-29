using Domain.Entities;

namespace Domain.Common;

public enum CancellationStatus
{
    StillPossible,
    DeadlineExpired
}

/// <summary>
/// US12: A visit is evaluated for the current personalization only.
/// </summary>
public record PlannedVisit(
    DateTimeOffset? PlannedDateTime,
    DateTimeOffset? CancellationExpiry,
    CancellationStatus? Status)
{
    public static Result<PlannedVisit> Evaluate(
        ExperienceProposal proposal,
        DateTimeOffset? plannedDateTime,
        DateTimeOffset now)
    {
        if (plannedDateTime is not { } start)
            return Result<PlannedVisit>.Success(new PlannedVisit(null, null,
                proposal.CancellationDeadlineHours == null ? CancellationStatus.StillPossible : null));

        if (start < now)
            return Result<PlannedVisit>.Failure("The planned visit cannot be in the past.");

        if (proposal.TimeSlots.Count > 0 && !proposal.TimeSlots.Any(slot => slot.Contains(start)))
            return Result<PlannedVisit>.Failure("The planned visit must fall within an available time slot for that day.");

        if (proposal.CancellationDeadlineHours is not { } hours)
            return Result<PlannedVisit>.Success(new PlannedVisit(start, null, CancellationStatus.StillPossible));

        // US11 allows any non-negative Int32, including intervals longer than the calendar range.
        if (hours > Math.Min(start.Ticks, start.UtcTicks) / TimeSpan.TicksPerHour)
            return Result<PlannedVisit>.Failure("The cancellation expiry is outside the supported date range.");

        var expiry = start.AddHours(-hours);
        var status = HasExpired(proposal, start, now)
            ? CancellationStatus.DeadlineExpired
            : CancellationStatus.StillPossible;
        return Result<PlannedVisit>.Success(new PlannedVisit(start, expiry, status));
    }

    /// <summary>
    /// US12 AC05: A previous visit may be in the past. Compare remaining time directly
    /// so even a deadline outside the calendar range cannot block deselection.
    /// </summary>
    public static bool HasExpired(ExperienceProposal proposal, DateTimeOffset start, DateTimeOffset now)
    {
        if (proposal.CancellationDeadlineHours is not { } hours)
            return false;

        var remaining = start - now;
        return remaining < TimeSpan.Zero || remaining.Ticks / TimeSpan.TicksPerHour < hours;
    }
}
