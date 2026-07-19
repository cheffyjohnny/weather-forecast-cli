using WeatherForecastCli.Services;
using Xunit;

namespace WeatherForecastCli.Tests;

public class DateRangePlannerTests
{
    private static readonly DateOnly Today = new(2026, 7, 17);

    [Fact]
    public void EntirelyWithinForecastRange_HasNoHistoricalPortion()
    {
        var plan = DateRangePlanner.Plan(Today, daysAhead: 10, widestForecastDays: 15);

        Assert.True(plan.HasForecastPortion);
        Assert.False(plan.HasHistoricalPortion);
        Assert.Equal(new DateOnly(2026, 7, 18), plan.RangeStart);
        Assert.Equal(new DateOnly(2026, 7, 27), plan.ForecastEnd);
        Assert.Equal(new DateOnly(2026, 7, 27), plan.TargetDate);
    }

    [Fact]
    public void ExactlyAtForecastBoundary_HasNoHistoricalPortion()
    {
        var plan = DateRangePlanner.Plan(Today, daysAhead: 15, widestForecastDays: 15);

        Assert.True(plan.HasForecastPortion);
        Assert.False(plan.HasHistoricalPortion);
        Assert.Equal(plan.TargetDate, plan.ForecastEnd);
    }

    [Fact]
    public void BeyondForecastRange_SplitsIntoForecastAndHistoricalPortions()
    {
        var plan = DateRangePlanner.Plan(Today, daysAhead: 20, widestForecastDays: 15);

        Assert.True(plan.HasForecastPortion);
        Assert.True(plan.HasHistoricalPortion);
        Assert.Equal(new DateOnly(2026, 7, 18), plan.RangeStart);
        Assert.Equal(new DateOnly(2026, 8, 1), plan.ForecastEnd); // today + 15
        Assert.Equal(new DateOnly(2026, 8, 6), plan.TargetDate); // today + 20
    }

    [Fact]
    public void DaysAheadOfOne_ProducesExactlyOneForecastDay()
    {
        var plan = DateRangePlanner.Plan(Today, daysAhead: 1, widestForecastDays: 15);

        Assert.Equal(plan.RangeStart, plan.ForecastEnd);
        Assert.Equal(new DateOnly(2026, 7, 18), plan.RangeStart);
    }
}
