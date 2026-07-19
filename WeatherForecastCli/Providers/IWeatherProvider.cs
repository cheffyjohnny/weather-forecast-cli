using WeatherForecastCli.Models;

namespace WeatherForecastCli.Providers;

public interface IWeatherProvider
{
    string Name { get; }

    int MaxForecastDays { get; }

    // How many days into the past this provider's historical endpoint can reach. 0 = not supported.
    int MaxHistoryDays { get; }

    // Human-readable explanation of why the ranges above are what they are (plan limits, etc).
    string CapabilityNote { get; }

    Task<IReadOnlyList<DailyForecast>> GetForecastAsync(
        double latitude, double longitude, DateOnly start, DateOnly end, CancellationToken ct);

    Task<DailyForecast?> GetHistoricalAsync(
        double latitude, double longitude, DateOnly date, CancellationToken ct);
}
