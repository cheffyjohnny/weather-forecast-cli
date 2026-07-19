using WeatherForecastCli.Providers;
using Xunit;

namespace WeatherForecastCli.Tests;

public class WmoWeatherCodeTests
{
    [Theory]
    [InlineData(0, "Clear sky")]
    [InlineData(1, "Partly cloudy")]
    [InlineData(2, "Partly cloudy")]
    [InlineData(3, "Partly cloudy")]
    [InlineData(45, "Fog")]
    [InlineData(61, "Rain")]
    [InlineData(65, "Rain")]
    [InlineData(71, "Snow")]
    [InlineData(95, "Thunderstorm")]
    [InlineData(99, "Thunderstorm with hail")]
    public void Describe_MapsKnownCodes(int code, string expected)
    {
        Assert.Equal(expected, WmoWeatherCode.Describe(code));
    }

    [Fact]
    public void Describe_UnknownCode_FallsBackToUnknown()
    {
        Assert.Equal("Unknown", WmoWeatherCode.Describe(-1));
        Assert.Equal("Unknown", WmoWeatherCode.Describe(12345));
    }
}
