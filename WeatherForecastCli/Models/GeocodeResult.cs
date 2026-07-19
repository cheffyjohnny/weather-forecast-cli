namespace WeatherForecastCli.Models;

public sealed record GeocodeResult(
    string Name,
    string? Admin1,
    string CountryCode,
    double Latitude,
    double Longitude
)
{
    public string DisplayName => Admin1 is null
        ? $"{Name}, {CountryCode}"
        : $"{Name}, {Admin1}, {CountryCode}";
}
