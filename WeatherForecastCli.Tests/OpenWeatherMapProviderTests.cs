using WeatherForecastCli.Providers;
using Xunit;

namespace WeatherForecastCli.Tests;

public class OpenWeatherMapProviderTests
{
    private static long UnixSeconds(int year, int month, int day, int hour) =>
        new DateTimeOffset(year, month, day, hour, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();

    private static OpenWeatherMapProvider.ForecastItem Item(
        int hour, string description, double tempMax, double tempMin, double pop, double rain3h = 0) =>
        new(
            Dt: UnixSeconds(2026, 7, 18, hour),
            Main: new OpenWeatherMapProvider.MainBlock(tempMax, tempMin),
            Weather: new List<OpenWeatherMapProvider.WeatherBlock> { new(description) },
            Pop: pop,
            Rain: rain3h > 0 ? new OpenWeatherMapProvider.PrecipBlock(rain3h) : null,
            Snow: null
        );

    [Fact]
    public void AggregateDaily_PicksConditionClosestToMidday()
    {
        var items = new[]
        {
            Item(hour: 0, description: "Clear", tempMax: 10, tempMin: 5, pop: 0),
            Item(hour: 12, description: "Rain", tempMax: 15, tempMin: 8, pop: 0.8),
            Item(hour: 21, description: "Cloudy", tempMax: 12, tempMin: 6, pop: 0.1),
        };

        var result = OpenWeatherMapProvider.AggregateDaily(
            items, timezoneOffsetSeconds: 0, start: new DateOnly(2026, 7, 18), end: new DateOnly(2026, 7, 18));

        var day = Assert.Single(result);
        Assert.Equal("Rain", day.Condition);
    }

    [Fact]
    public void AggregateDaily_AggregatesTempAndPrecipAcrossSlots()
    {
        var items = new[]
        {
            Item(hour: 0, description: "Clear", tempMax: 10, tempMin: 5, pop: 0.2, rain3h: 1.0),
            Item(hour: 12, description: "Rain", tempMax: 18, tempMin: 8, pop: 0.9, rain3h: 2.5),
            Item(hour: 21, description: "Cloudy", tempMax: 12, tempMin: 3, pop: 0.4, rain3h: 0),
        };

        var result = OpenWeatherMapProvider.AggregateDaily(
            items, timezoneOffsetSeconds: 0, start: new DateOnly(2026, 7, 18), end: new DateOnly(2026, 7, 18));

        var day = Assert.Single(result);
        Assert.Equal(18, day.TempMaxC); // max of the three
        Assert.Equal(3, day.TempMinC);  // min of the three
        Assert.Equal(3.5, day.PrecipitationMm); // 1.0 + 2.5 + 0
        Assert.Equal(90, day.PrecipitationProbabilityPercent); // max(0.2, 0.9, 0.4) * 100
    }

    [Fact]
    public void AggregateDaily_FiltersOutDaysOutsideRequestedRange()
    {
        var items = new[]
        {
            Item(hour: 12, description: "Rain", tempMax: 15, tempMin: 8, pop: 0.5),
            new OpenWeatherMapProvider.ForecastItem(
                Dt: UnixSeconds(2026, 7, 25, 12),
                Main: new OpenWeatherMapProvider.MainBlock(20, 10),
                Weather: new List<OpenWeatherMapProvider.WeatherBlock> { new("Sunny") },
                Pop: 0.1,
                Rain: null,
                Snow: null),
        };

        var result = OpenWeatherMapProvider.AggregateDaily(
            items, timezoneOffsetSeconds: 0, start: new DateOnly(2026, 7, 18), end: new DateOnly(2026, 7, 18));

        var day = Assert.Single(result);
        Assert.Equal(new DateOnly(2026, 7, 18), day.Date);
    }
}
