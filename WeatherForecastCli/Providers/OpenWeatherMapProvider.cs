using System.Net.Http.Json;
using System.Text.Json.Serialization;
using WeatherForecastCli.Models;

namespace WeatherForecastCli.Providers;

// Uses the free tier (5 day / 3 hour forecast) only. One Call 3.0 historical data requires billing setup, so it's not supported here.
public sealed class OpenWeatherMapProvider : IWeatherProvider
{
    private readonly HttpClient _http;
    private readonly string _apiKey;

    public OpenWeatherMapProvider(HttpClient http, string apiKey)
    {
        _http = http;
        _apiKey = apiKey;
    }

    public string Name => "OpenWeatherMap";

    public int MaxForecastDays => 5;

    // Not supported on the free tier (see GetHistoricalAsync).
    public int MaxHistoryDays => 0;

    public string CapabilityNote =>
        "Free tier. Forecast up to 5 days (3-hour steps aggregated to daily). No historical data — that requires a paid One Call 3.0 subscription.";

    public async Task<IReadOnlyList<DailyForecast>> GetForecastAsync(
        double latitude, double longitude, DateOnly start, DateOnly end, CancellationToken ct)
    {
        var url = "https://api.openweathermap.org/data/2.5/forecast"
            + $"?lat={latitude}&lon={longitude}&units=metric&appid={_apiKey}";

        var response = await _http.GetFromJsonAsync<ForecastResponse>(url, ct);
        if (response?.List is null)
            return Array.Empty<DailyForecast>();

        return AggregateDaily(response.List, response.City?.Timezone ?? 0, start, end);
    }

    // Groups OpenWeatherMap's 3-hourly entries into daily buckets. Extracted as a pure function
    // (no HTTP) so the aggregation rules can be unit tested directly.
    internal static IReadOnlyList<DailyForecast> AggregateDaily(
        IReadOnlyList<ForecastItem> items, int timezoneOffsetSeconds, DateOnly start, DateOnly end)
    {
        return items
            .Select(item => (
                Item: item,
                LocalTime: DateTimeOffset.FromUnixTimeSeconds(item.Dt).UtcDateTime.AddSeconds(timezoneOffsetSeconds)))
            .GroupBy(x => DateOnly.FromDateTime(x.LocalTime))
            .Where(g => g.Key >= start && g.Key <= end)
            .Select(g => new DailyForecast(
                g.Key,
                RepresentativeCondition(g),
                g.Max(x => x.Item.Main?.TempMax),
                g.Min(x => x.Item.Main?.TempMin),
                g.Sum(x => (x.Item.Rain?.ThreeHour ?? 0) + (x.Item.Snow?.ThreeHour ?? 0)),
                g.Max(x => x.Item.Pop) * 100
            ))
            .ToList();
    }

    // The 3-hour slot closest to local midday is the most representative single reading for the day
    // (better than e.g. picking whichever slot happens to have the longest description string).
    private static string RepresentativeCondition(IEnumerable<(ForecastItem Item, DateTime LocalTime)> dayGroup)
    {
        var midday = TimeSpan.FromHours(12);
        var closestToMidday = dayGroup
            .OrderBy(x => Math.Abs((x.LocalTime.TimeOfDay - midday).TotalMinutes))
            .First();

        return closestToMidday.Item.Weather?.FirstOrDefault()?.Description ?? "Unknown";
    }

    // Historical data isn't available on the free tier (requires One Call 3.0 billing setup)
    public Task<DailyForecast?> GetHistoricalAsync(
        double latitude, double longitude, DateOnly date, CancellationToken ct)
        => Task.FromResult<DailyForecast?>(null);

    private sealed record ForecastResponse(
        [property: JsonPropertyName("list")] List<ForecastItem>? List,
        [property: JsonPropertyName("city")] City? City
    );

    private sealed record City([property: JsonPropertyName("timezone")] int Timezone);

    internal sealed record ForecastItem(
        [property: JsonPropertyName("dt")] long Dt,
        [property: JsonPropertyName("main")] MainBlock? Main,
        [property: JsonPropertyName("weather")] List<WeatherBlock>? Weather,
        [property: JsonPropertyName("pop")] double Pop,
        [property: JsonPropertyName("rain")] PrecipBlock? Rain,
        [property: JsonPropertyName("snow")] PrecipBlock? Snow
    );

    internal sealed record MainBlock(
        [property: JsonPropertyName("temp_max")] double? TempMax,
        [property: JsonPropertyName("temp_min")] double? TempMin
    );

    internal sealed record WeatherBlock([property: JsonPropertyName("description")] string? Description);

    internal sealed record PrecipBlock([property: JsonPropertyName("3h")] double? ThreeHour);
}
