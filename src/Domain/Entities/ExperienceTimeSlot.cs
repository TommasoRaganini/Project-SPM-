using Domain.Common;

namespace Domain.Entities;

/// <summary>
/// A weekly interval in local time on a single day (US07 AC05).
/// </summary>
public class ExperienceTimeSlot
{
    public Guid Id { get; private set; }
    public Guid ProposalId { get; private set; }
    public DayOfWeek Day { get; private set; }
    public TimeOnly StartTime { get; private set; }
    public TimeOnly EndTime { get; private set; }

    private ExperienceTimeSlot() { }

    public static Result<ExperienceTimeSlot> Create(string? day, TimeOnly? startTime, TimeOnly? endTime)
    {
        if (!Enum.TryParse<DayOfWeek>(day, true, out var weekday) ||
            !string.Equals(day?.Trim(), weekday.ToString(), StringComparison.OrdinalIgnoreCase) ||
            !Enum.IsDefined(weekday))
            return Result<ExperienceTimeSlot>.Failure("Day must be a weekday name.");

        if (startTime == null || endTime == null)
            return Result<ExperienceTimeSlot>.Failure("StartTime and EndTime are required.");

        // PostgreSQL stores time to the microsecond. Validate the values that will be saved.
        startTime = new TimeOnly(startTime.Value.Ticks - startTime.Value.Ticks % TimeSpan.TicksPerMicrosecond);
        endTime = new TimeOnly(endTime.Value.Ticks - endTime.Value.Ticks % TimeSpan.TicksPerMicrosecond);
        if (startTime >= endTime)
            return Result<ExperienceTimeSlot>.Failure("StartTime must precede EndTime.");

        return Result<ExperienceTimeSlot>.Success(new ExperienceTimeSlot
        {
            Id = Guid.NewGuid(),
            Day = weekday,
            StartTime = startTime.Value,
            EndTime = endTime.Value
        });
    }
}
