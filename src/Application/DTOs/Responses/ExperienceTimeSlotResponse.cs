using Domain.Entities;

namespace Application.DTOs.Responses;

public record ExperienceTimeSlotResponse(string Day, TimeOnly StartTime, TimeOnly EndTime)
{
    public static IReadOnlyList<ExperienceTimeSlotResponse> FromProposal(ExperienceProposal proposal) =>
        proposal.TimeSlots
            .OrderBy(slot => slot.Day)
            .ThenBy(slot => slot.StartTime)
            .Select(slot => new ExperienceTimeSlotResponse(slot.Day.ToString(), slot.StartTime, slot.EndTime))
            .ToList();
}
