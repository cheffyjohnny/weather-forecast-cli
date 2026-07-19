using System.Collections.Concurrent;
using System.Text.Json;
using Spectre.Console;
using WeatherForecastCli.Models;
using WeatherForecastCli.Providers;
using WeatherForecastCli.Services;

var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
var geocoder = new GeocodingService(http);

var providers = new List<IWeatherProvider> { new OpenMeteoProvider(http) };

var owmKey = Environment.GetEnvironmentVariable("OPENWEATHERMAP_API_KEY");
if (!string.IsNullOrWhiteSpace(owmKey))
    providers.Add(new OpenWeatherMapProvider(http, owmKey));

var weatherApiKey = Environment.GetEnvironmentVariable("WEATHERAPI_API_KEY");
if (!string.IsNullOrWhiteSpace(weatherApiKey))
    providers.Add(new WeatherApiProvider(http, weatherApiKey));

var failures = new ConcurrentBag<string>(); // providers are now fetched in parallel, so this needs to be thread-safe

// Caps how many HTTP calls run at once across all providers. Historical mode alone can generate
// dozens of calls (days x providers x 2 years) — firing them all at once trips free-tier rate limits
// (observed: Open-Meteo returning 429s), so we trade a little speed for staying under those limits.
var httpConcurrencyLimiter = new SemaphoreSlim(4);

AnsiConsole.Write(new Rule("[bold]Multi-Source Weather CLI[/]").LeftJustified());

// 1. Location
GeocodeResult location;
while (true)
{
    var query = AnsiConsole.Ask<string>("Enter a location to check (e.g. Melbourne):");
    var results = await geocoder.SearchAsync(query, CancellationToken.None);

    if (results.Count == 0)
    {
        AnsiConsole.MarkupLine("[red]No results found. Please try again.[/]");
        continue;
    }

    if (results.Count == 1)
    {
        location = results[0];
        break;
    }

    // Some geocoding results share an identical display name (e.g. two distinct towns both
    // named "Melbourne, England, GB") — append coordinates only for the ones that collide,
    // so the picker doesn't show indistinguishable duplicate entries.
    var duplicateNames = results
        .GroupBy(r => r.DisplayName)
        .Where(g => g.Count() > 1)
        .Select(g => g.Key)
        .ToHashSet();

    string Label(GeocodeResult r) => duplicateNames.Contains(r.DisplayName)
        ? $"{r.DisplayName} ({r.Latitude:0.00}, {r.Longitude:0.00})"
        : r.DisplayName;

    location = AnsiConsole.Prompt(
        new SelectionPrompt<GeocodeResult>()
            .Title("Multiple matches found. Pick one:")
            .UseConverter(Label)
            .AddChoices(results));
    break;
}

AnsiConsole.MarkupLine($"[green]Selected location:[/] {location.DisplayName} ({location.Latitude}, {location.Longitude})");

// 2. Date
var daysAhead = AnsiConsole.Ask<int>("How many days from today do you want to check? (enter a number, e.g. 20)");
var today = DateOnly.FromDateTime(DateTime.Today);
var widestForecastDays = providers.Max(p => p.MaxForecastDays);
var plan = DateRangePlanner.Plan(today, daysAhead, widestForecastDays);
var (targetDate, rangeStart, forecastEnd, hasForecastPortion, hasHistoricalPortion) = plan;

if (hasHistoricalPortion)
    AnsiConsole.MarkupLine(
        $"[green]Day 1-{widestForecastDays}[/] are within forecast range. " +
        $"[yellow]Day {widestForecastDays + 1}-{daysAhead}[/] ({forecastEnd.AddDays(1):yyyy-MM-dd} to {targetDate:yyyy-MM-dd}) exceed every platform's forecast range — showing historical data for the same dates last year and the year before instead.");
else
    AnsiConsole.MarkupLine($"[green]{targetDate:yyyy-MM-dd}[/] is within forecast range. Fetching each platform's forecast. (Coverage varies by platform, so some cells may be blank.)");

// 3. Fetch + render forecast table (days 1..min(daysAhead, widest range))
if (hasForecastPortion)
{
    var forecastResults = new Dictionary<IWeatherProvider, IReadOnlyList<DailyForecast>>();

    await AnsiConsole.Status().StartAsync("Fetching forecast...", async ctx =>
    {
        var fetches = providers.Select(async provider =>
        {
            var providerEnd = today.AddDays(Math.Min(daysAhead, provider.MaxForecastDays));
            var data = providerEnd < rangeStart
                ? Array.Empty<DailyForecast>()
                : await SafeCallAsync(
                    provider.Name,
                    () => provider.GetForecastAsync(location.Latitude, location.Longitude, rangeStart, providerEnd, CancellationToken.None),
                    Array.Empty<DailyForecast>());
            return (Provider: provider, Data: data);
        });

        foreach (var (provider, data) in await Task.WhenAll(fetches))
            forecastResults[provider] = data;
    });

    var forecastTable = new Table().Title($"{location.DisplayName} — Forecast");
    forecastTable.AddColumn("Date");
    foreach (var provider in providers)
        forecastTable.AddColumn(provider.Name);

    for (var d = rangeStart; d <= forecastEnd; d = d.AddDays(1))
    {
        var row = new List<string> { d.ToString("yyyy-MM-dd (ddd)") };
        foreach (var provider in providers)
        {
            var forecast = forecastResults[provider].FirstOrDefault(f => f.Date == d);
            row.Add(FormatCell(forecast));
        }
        forecastTable.AddRow(row.ToArray());
    }

    AnsiConsole.Write(forecastTable);
}

// 4. Fetch + render historical table (days beyond every platform's forecast range)
if (hasHistoricalPortion)
{
    var futureDates = new List<DateOnly>();
    for (var d = forecastEnd.AddDays(1); d <= targetDate; d = d.AddDays(1))
        futureDates.Add(d);

    var historyResults = new Dictionary<(IWeatherProvider Provider, DateOnly FutureDate, int YearsAgo), DailyForecast?>();

    await AnsiConsole.Status().StartAsync("Fetching historical data...", async ctx =>
    {
        var fetches =
            from provider in providers
            from futureDate in futureDates
            from yearsAgo in new[] { 1, 2 }
            select FetchOneAsync(provider, futureDate, yearsAgo);

        foreach (var (key, value) in await Task.WhenAll(fetches))
            historyResults[key] = value;

        async Task<((IWeatherProvider Provider, DateOnly FutureDate, int YearsAgo) Key, DailyForecast? Value)> FetchOneAsync(
            IWeatherProvider provider, DateOnly futureDate, int yearsAgo)
        {
            var pastDate = futureDate.AddYears(-yearsAgo);
            var daysBack = today.DayNumber - pastDate.DayNumber;
            var value = daysBack > provider.MaxHistoryDays
                ? null
                : await SafeCallAsync(
                    provider.Name,
                    () => provider.GetHistoricalAsync(location.Latitude, location.Longitude, pastDate, CancellationToken.None),
                    (DailyForecast?)null);
            return ((provider, futureDate, yearsAgo), value);
        }
    });

    AnsiConsole.MarkupLine($"\n[bold]{location.DisplayName} — Historical (forecast range exceeded)[/]");

    // One compact table per provider instead of a single wide table — a 7+ column table
    // (date + 2 per provider) wraps unreadably in a normal terminal width.
    foreach (var provider in providers)
    {
        var providerTable = new Table().Title(provider.Name);
        providerTable.AddColumn("Target date");
        providerTable.AddColumn("1yr ago");
        providerTable.AddColumn("2yr ago");

        foreach (var futureDate in futureDates)
        {
            providerTable.AddRow(
                futureDate.ToString("yyyy-MM-dd (ddd)"),
                FormatCell(historyResults[(provider, futureDate, 1)]),
                FormatCell(historyResults[(provider, futureDate, 2)]));
        }

        AnsiConsole.Write(providerTable);
    }
}

AnsiConsole.MarkupLine("\n[bold]Why coverage differs by platform:[/]");
foreach (var provider in providers)
    AnsiConsole.MarkupLine($"  [grey]{provider.Name}:[/] {provider.CapabilityNote}");

if (failures.Count > 0)
{
    AnsiConsole.MarkupLine("\n[yellow]Some providers failed and were left blank:[/]");
    foreach (var failure in failures)
        AnsiConsole.MarkupLine($"  [grey]- {failure}[/]");
}

return;

async Task<T> SafeCallAsync<T>(string providerName, Func<Task<T>> call, T fallback)
{
    await httpConcurrencyLimiter.WaitAsync();
    try
    {
        return await call();
    }
    catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException)
    {
        // Only swallow failures we expect from a third-party API (network errors, bad JSON, timeouts).
        // Anything else (e.g. a NullReferenceException from a mapping bug) should crash loudly, not
        // silently render as a blank cell.
        var reason = ex is TaskCanceledException ? "request timed out" : ex.Message;
        failures.Add($"{providerName}: {reason}");
        return fallback;
    }
    finally
    {
        httpConcurrencyLimiter.Release();
    }
}

static string FormatCell(DailyForecast? f)
{
    if (f is null)
        return "[grey]-[/]";

    // Show both metrics when a provider gives us both, instead of picking one and silently
    // dropping the other.
    var parts = new List<string>();
    if (f.PrecipitationProbabilityPercent is { } prob)
        parts.Add($"{prob:0}% rain");
    if (f.PrecipitationMm is { } mm)
        parts.Add($"{mm:0.0}mm");
    var precip = string.Join(" / ", parts);

    return $"{f.Condition}\n{f.TempMinC:0.0}° ~ {f.TempMaxC:0.0}°C {precip}".Trim();
}
