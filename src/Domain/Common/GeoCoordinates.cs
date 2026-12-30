namespace Domain.Common;

/// <summary>
/// Value object representing validated geographic coordinates.
/// </summary>
public readonly record struct GeoCoordinates(double Latitude, double Longitude)
{
    public static Result<GeoCoordinates> Create(double latitude, double longitude)
    {
        var errors = new List<string>();

        if (double.IsNaN(latitude) || double.IsInfinity(latitude) || latitude < -90 || latitude > 90)
            errors.Add("Latitude must be between -90 and 90.");

        if (double.IsNaN(longitude) || double.IsInfinity(longitude) || longitude < -180 || longitude > 180)
            errors.Add("Longitude must be between -180 and 180.");

        if (errors.Count > 0)
            return Result<GeoCoordinates>.Failure(errors);

        return Result<GeoCoordinates>.Success(new GeoCoordinates(latitude, longitude));
    }
}

