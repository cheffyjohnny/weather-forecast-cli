namespace WeatherForecastCli.Models;

public sealed record DailyForecast(
    DateOnly Date,
    string Condition,
    double? TempMaxC,
    double? TempMinC,
    double? PrecipitationMm,
    double? PrecipitationProbabilityPercent
);
