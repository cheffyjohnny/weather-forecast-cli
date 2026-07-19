# Weather Forecast CLI

A .NET CLI that compares weather forecasts from multiple platforms side by side, instead of trusting a single source.

## Usage

```bash
cd WeatherForecastCli
dotnet run
```

1. Enter a location (city/suburb) → searched via the Open-Meteo Geocoding API, pick from multiple matches if needed
2. Enter how many days from today to check
3. Results are rendered as up to two side-by-side tables, split at the forecast boundary (15 days, the widest range among active platforms):
   - **Forecast table** — every day from tomorrow up to that boundary (or your requested day count, whichever is smaller), one column per platform
   - **Historical table** — any remaining days beyond the boundary, one row per day with two sub-columns per platform (same calendar date 1 year ago / 2 years ago), since no platform can forecast that far out

If your requested range is entirely within the forecast boundary, only the forecast table is shown. If it's entirely beyond it... that can't happen, since the forecast table always covers day 1 up to the boundary first.

## Data sources

| Platform | Key required | Forecast range | Historical data |
|---|---|---|---|
| Open-Meteo | No | 15 days | Yes (ERA5-based) |
| OpenWeatherMap | Yes (free tier) | 5 days | No (free tier only; One Call 3.0 requires billing setup) |
| WeatherAPI.com | Yes (free tier) | 3 days (may vary by plan) | Last 8 days only (confirmed empirically; free tier rejects anything older with error code 1008) |

Only Open-Meteo is active by default. To enable OpenWeatherMap/WeatherAPI, set these environment variables:

```bash
export OPENWEATHERMAP_API_KEY="..."
export WEATHERAPI_API_KEY="..."
```

- Get an OpenWeatherMap key: https://openweathermap.org/api
- Get a WeatherAPI key: https://www.weatherapi.com/

Since each platform supports a different forecast range, a platform's column shows a blank cell once the requested date is beyond what it supports. If a provider call fails outright (bad key, plan limits, etc.), the app doesn't crash — it leaves that cell blank and prints a summary of which providers failed at the end.

## Tests

```bash
dotnet test
```

Covers the date-range splitting logic (`DateRangePlanner`), WMO weather code mapping, and OpenWeatherMap's 3-hourly→daily aggregation — the pure, provider-agnostic logic that's easy to get subtly wrong.
