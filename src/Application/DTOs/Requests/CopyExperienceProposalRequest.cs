using System.Text.Json.Serialization;
using Domain.Entities;

namespace Application.DTOs.Requests;

/// <summary>
/// US08 AC02: Omitted fields keep their original values. Send null for duration
/// or cancellation deadline, or an empty list for time slots to remove them from the copy.
/// </summary>
public class CopyExperienceProposalRequest
{
    // An explicit null is an edit and must go through the same validation as US07.
    private sealed record Edit<T>(T Value);

    private readonly Edit<string?>? _title;
    private readonly Edit<string?>? _description;
    private readonly Edit<double?>? _latitude;
    private readonly Edit<double?>? _longitude;
    private readonly Edit<string?>? _pricingType;
    private readonly Edit<decimal?>? _price;
    private readonly Edit<int?>? _durationMinutes;
    private readonly Edit<int?>? _cancellationDeadlineHours;
    private readonly Edit<IReadOnlyList<ExperienceTimeSlotRequest?>?>? _timeSlots;

    public string? Title { get => _title?.Value; init => _title = new(value); }
    public string? Description { get => _description?.Value; init => _description = new(value); }
    public double? Latitude { get => _latitude?.Value; init => _latitude = new(value); }
    public double? Longitude { get => _longitude?.Value; init => _longitude = new(value); }
    public string? PricingType { get => _pricingType?.Value; init => _pricingType = new(value); }
    public decimal? Price { get => _price?.Value; init => _price = new(value); }
    public int? DurationMinutes { get => _durationMinutes?.Value; init => _durationMinutes = new(value); }

    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public int? CancellationDeadlineHours
    {
        get => _cancellationDeadlineHours?.Value;
        init => _cancellationDeadlineHours = new(value);
    }

    public IReadOnlyList<ExperienceTimeSlotRequest?>? TimeSlots
    {
        get => _timeSlots?.Value;
        init => _timeSlots = new(value);
    }

    internal SubmitExperienceProposalRequest ApplyTo(ExperienceProposal original) => new(
        _title == null ? original.Title : Title,
        _description == null ? original.Description : Description,
        _latitude == null ? original.Latitude : Latitude,
        _longitude == null ? original.Longitude : Longitude,
        _pricingType == null ? original.PricingType.ToString() : PricingType,
        _price == null ? original.Price : Price,
        _durationMinutes == null ? original.DurationMinutes : DurationMinutes,
        _timeSlots == null
            ? original.TimeSlots.Select(slot => new ExperienceTimeSlotRequest(
                slot.Day.ToString(), slot.StartTime, slot.EndTime)).ToList()
            : TimeSlots,
        _cancellationDeadlineHours == null ? original.CancellationDeadlineHours : CancellationDeadlineHours);
}
