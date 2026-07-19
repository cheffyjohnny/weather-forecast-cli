using System.Net.Http.Json;
using System.Text.Json.Serialization;
using WeatherForecastCli.Models;

namespace WeatherForecastCli.Services;

public sealed class GeocodingService
{
    private readonly HttpClient _http;

    public GeocodingService(HttpClient http) => _http = http;

    public async Task<IReadOnlyList<GeocodeResult>> SearchAsync(string query, CancellationToken ct)
    {
        var url = $"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(query)}&count=10&language=en&format=json";
        var response = await _http.GetFromJsonAsync<GeocodingResponse>(url, ct);

        if (response?.Results is null)
            return Array.Empty<GeocodeResult>();

        return response.Results
            .Select(r => new GeocodeResult(r.Name, r.Admin1, r.CountryCode, r.Latitude, r.Longitude))
            .ToList();
    }

    private sealed record GeocodingResponse(
        [property: JsonPropertyName("results")] List<GeocodingEntry>? Results
    );

    private sealed record GeocodingEntry(
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("latitude")] double Latitude,
        [property: JsonPropertyName("longitude")] double Longitude,
        [property: JsonPropertyName("country_code")] string CountryCode,
        [property: JsonPropertyName("admin1")] string? Admin1
    );
}
