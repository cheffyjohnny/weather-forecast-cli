using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using WeatherForecastCli.Models;

namespace WeatherForecastCli.Providers;

public sealed class OpenMeteoProvider : IWeatherProvider
{
    private readonly HttpClient _http;

    public OpenMeteoProvider(HttpClient http) => _http = http;

    public string Name => "Open-Meteo";

    // Confirmed empirically: end_date beyond today+15 returns 400 ("out of allowed range"),
    // even though Open-Meteo's marketing calls it a "16-day forecast" (that count includes today).
    public int MaxForecastDays => 15;

    // Archive API goes back to 1940, so effectively unbounded for our purposes.
    public int MaxHistoryDays => int.MaxValue;

    public string CapabilityNote =>
        "Free, no key required. Forecast up to 15 days ahead; historical archive (ERA5-based) has no practical lookback limit.";

    public async Task<IReadOnlyList<DailyForecast>> GetForecastAsync(
        double latitude, double longitude, DateOnly start, DateOnly end, CancellationToken ct)
    {
        var url = "https://api.open-meteo.com/v1/forecast"
            + $"?latitude={latitude}&longitude={longitude}"
            + "&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_sum,precipitation_probability_max"
            + $"&start_date={start:yyyy-MM-dd}&end_date={end:yyyy-MM-dd}"
            + "&timezone=auto";

        var response = await _http.GetFromJsonAsync<DailyResponse>(url, ct);
        return MapDaily(response);
    }

    public async Task<DailyForecast?> GetHistoricalAsync(
        double latitude, double longitude, DateOnly date, CancellationToken ct)
    {
        var url = "https://archive-api.open-meteo.com/v1/archive"
            + $"?latitude={latitude}&longitude={longitude}"
            + "&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_sum"
            + $"&start_date={date:yyyy-MM-dd}&end_date={date:yyyy-MM-dd}"
            + "&timezone=auto";

        var response = await _http.GetFromJsonAsync<DailyResponse>(url, ct);
        return MapDaily(response).FirstOrDefault();
    }

    private static IReadOnlyList<DailyForecast> MapDaily(DailyResponse? response)
    {
        if (response?.Daily?.Time is null)
            return Array.Empty<DailyForecast>();

        var daily = response.Daily;
        var result = new List<DailyForecast>();

        for (var i = 0; i < daily.Time.Count; i++)
        {
            var code = daily.WeatherCode?.ElementAtOrDefault(i) ?? -1;
            result.Add(new DailyForecast(
                DateOnly.Parse(daily.Time[i], CultureInfo.InvariantCulture),
                code >= 0 ? WmoWeatherCode.Describe(code) : "Unknown",
                daily.TempMax?.ElementAtOrDefault(i),
                daily.TempMin?.ElementAtOrDefault(i),
                daily.PrecipitationSum?.ElementAtOrDefault(i),
                daily.PrecipitationProbabilityMax?.ElementAtOrDefault(i)
            ));
        }

        return result;
    }

    private sealed record DailyResponse(
        [property: JsonPropertyName("daily")] DailyBlock? Daily
    );

    private sealed record DailyBlock(
        [property: JsonPropertyName("time")] List<string>? Time,
        [property: JsonPropertyName("weather_code")] List<int>? WeatherCode,
        [property: JsonPropertyName("temperature_2m_max")] List<double?>? TempMax,
        [property: JsonPropertyName("temperature_2m_min")] List<double?>? TempMin,
        [property: JsonPropertyName("precipitation_sum")] List<double?>? PrecipitationSum,
        [property: JsonPropertyName("precipitation_probability_max")] List<double?>? PrecipitationProbabilityMax
    );
}
