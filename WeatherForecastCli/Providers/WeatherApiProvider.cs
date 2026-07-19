using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using WeatherForecastCli.Models;

namespace WeatherForecastCli.Providers;

// Free tier forecast is capped at 3 days (may vary by plan). history.json is available on the free tier too.
public sealed class WeatherApiProvider : IWeatherProvider
{
    private readonly HttpClient _http;
    private readonly string _apiKey;

    public WeatherApiProvider(HttpClient http, string apiKey)
    {
        _http = http;
        _apiKey = apiKey;
    }

    public string Name => "WeatherAPI";

    public int MaxForecastDays => 3;

    // Confirmed empirically: free tier's history.json returns error code 1008 beyond 8 days back.
    public int MaxHistoryDays => 8;

    public string CapabilityNote =>
        "Free tier. Forecast up to 3 days. Historical data limited to the last 8 days (API error 1008 beyond that — plan restriction).";

    public async Task<IReadOnlyList<DailyForecast>> GetForecastAsync(
        double latitude, double longitude, DateOnly start, DateOnly end, CancellationToken ct)
    {
        var days = Math.Clamp((end.DayNumber - DateOnly.FromDateTime(DateTime.Today).DayNumber) + 1, 1, MaxForecastDays);
        var url = "https://api.weatherapi.com/v1/forecast.json"
            + $"?key={_apiKey}&q={latitude},{longitude}&days={days}&aqi=no&alerts=no";

        var response = await _http.GetFromJsonAsync<ForecastResponse>(url, ct);
        var forecastDays = response?.Forecast?.ForecastDay ?? new List<ForecastDay>();

        return forecastDays
            .Where(d => DateOnly.Parse(d.Date, CultureInfo.InvariantCulture) >= start && DateOnly.Parse(d.Date, CultureInfo.InvariantCulture) <= end)
            .Select(d => new DailyForecast(
                DateOnly.Parse(d.Date, CultureInfo.InvariantCulture),
                d.Day.Condition?.Text ?? "Unknown",
                d.Day.MaxTempC,
                d.Day.MinTempC,
                d.Day.TotalPrecipMm,
                d.Day.DailyChanceOfRain
            ))
            .ToList();
    }

    public async Task<DailyForecast?> GetHistoricalAsync(
        double latitude, double longitude, DateOnly date, CancellationToken ct)
    {
        var url = "https://api.weatherapi.com/v1/history.json"
            + $"?key={_apiKey}&q={latitude},{longitude}&dt={date:yyyy-MM-dd}";

        var response = await _http.GetFromJsonAsync<ForecastResponse>(url, ct);
        var day = response?.Forecast?.ForecastDay?.FirstOrDefault();
        if (day is null)
            return null;

        return new DailyForecast(
            DateOnly.Parse(day.Date, CultureInfo.InvariantCulture),
            day.Day.Condition?.Text ?? "Unknown",
            day.Day.MaxTempC,
            day.Day.MinTempC,
            day.Day.TotalPrecipMm,
            null
        );
    }

    private sealed record ForecastResponse([property: JsonPropertyName("forecast")] ForecastBlock? Forecast);

    private sealed record ForecastBlock([property: JsonPropertyName("forecastday")] List<ForecastDay>? ForecastDay);

    private sealed record ForecastDay(
        [property: JsonPropertyName("date")] string Date,
        [property: JsonPropertyName("day")] DayBlock Day
    );

    private sealed record DayBlock(
        [property: JsonPropertyName("maxtemp_c")] double? MaxTempC,
        [property: JsonPropertyName("mintemp_c")] double? MinTempC,
        [property: JsonPropertyName("totalprecip_mm")] double? TotalPrecipMm,
        [property: JsonPropertyName("daily_chance_of_rain")] double? DailyChanceOfRain,
        [property: JsonPropertyName("condition")] ConditionBlock? Condition
    );

    private sealed record ConditionBlock([property: JsonPropertyName("text")] string? Text);
}
