namespace WeatherForecastCli.Services;

public sealed record DateRangePlan(
    DateOnly TargetDate,
    DateOnly RangeStart,
    DateOnly ForecastEnd,
    bool HasForecastPortion,
    bool HasHistoricalPortion
);

// Splits a "N days ahead" request into a forecastable portion and a historical-fallback portion,
// based on the widest forecast range among the active providers. Pulled out of Program.cs so the
// date math can be unit tested without spinning up the whole CLI flow.
public static class DateRangePlanner
{
    public static DateRangePlan Plan(DateOnly today, int daysAhead, int widestForecastDays)
    {
        var targetDate = today.AddDays(daysAhead);
        var rangeStart = today.AddDays(1); // "N days ahead" means the next N days, not including today
        var forecastEnd = today.AddDays(Math.Min(daysAhead, widestForecastDays));

        return new DateRangePlan(
            targetDate,
            rangeStart,
            forecastEnd,
            HasForecastPortion: forecastEnd >= rangeStart,
            HasHistoricalPortion: daysAhead > widestForecastDays
        );
    }
}
