using RiskOps.Domain.Common;
using RiskOps.Domain.Entities;
using RiskOps.Domain.Enums;
using RiskOps.Domain.Services;

namespace RiskOps.Tests.Unit;

public sealed class RiskScoringEngineTests
{
    private static RiskScoringConfig DefaultConfig() => new()
    {
        Version = 1,
        LowMax = 4,
        ModerateMax = 9,
        HighMax = 16,
        CriticalMin = 17,
        LowSlaDays = 90,
        ModerateSlaDays = 60,
        HighSlaDays = 30,
        CriticalSlaDays = 7
    };

    [Theory]
    [InlineData(1, 1, 1, RiskLevel.Low, 90)]
    [InlineData(2, 2, 4, RiskLevel.Low, 90)]
    [InlineData(1, 5, 5, RiskLevel.Moderate, 60)]
    [InlineData(3, 3, 9, RiskLevel.Moderate, 60)]
    [InlineData(2, 5, 10, RiskLevel.High, 30)]
    [InlineData(4, 4, 16, RiskLevel.High, 30)]
    [InlineData(4, 5, 20, RiskLevel.Critical, 7)]
    [InlineData(5, 5, 25, RiskLevel.Critical, 7)]
    public void Calculate_MapsBoundaryScoresToExpectedBandAndSla(
        int likelihood, int severity, int expectedScore, RiskLevel expectedLevel, int expectedSla)
    {
        var result = RiskScoringEngine.Calculate(likelihood, severity, DefaultConfig());

        Assert.Equal(expectedScore, result.CalculatedScore);
        Assert.Equal(expectedLevel, result.Level);
        Assert.Equal(expectedSla, result.RecommendedSlaDays);
        Assert.Equal(1, result.ScoringConfigVersion);
        Assert.Contains($"{expectedScore}/25", result.Explanation);
        Assert.Contains("does not predict actual insurance losses", result.Explanation);
    }

    [Theory]
    [InlineData(0, 3)]
    [InlineData(6, 3)]
    [InlineData(3, 0)]
    [InlineData(3, 6)]
    [InlineData(-1, 2)]
    public void Calculate_RejectsOutOfRangeFactors(int likelihood, int severity)
    {
        Assert.Throws<ValidationDomainException>(() => RiskScoringEngine.Calculate(likelihood, severity, DefaultConfig()));
    }

    [Fact]
    public void Calculate_RespectsCustomOrganizationThresholds()
    {
        var strict = new RiskScoringConfig
        {
            Version = 3,
            LowMax = 3,
            ModerateMax = 6,
            HighMax = 12,
            CriticalMin = 13,
            LowSlaDays = 60,
            ModerateSlaDays = 30,
            HighSlaDays = 14,
            CriticalSlaDays = 3
        };

        var result = RiskScoringEngine.Calculate(3, 5, strict);
        Assert.Equal(15, result.CalculatedScore);
        Assert.Equal(RiskLevel.Critical, result.Level);
        Assert.Equal(3, result.RecommendedSlaDays);
        Assert.Contains("v3", result.Explanation);
    }

    [Fact]
    public void ValidateConfig_RejectsGapBetweenHighAndCritical()
    {
        var invalid = DefaultConfig();
        invalid.HighMax = 15;
        invalid.CriticalMin = 18;

        Assert.Throws<ValidationDomainException>(() => RiskScoringEngine.ValidateConfig(invalid));
    }

    [Fact]
    public void ValidateConfig_RejectsNonMonotonicSlaDays()
    {
        var invalid = DefaultConfig();
        invalid.CriticalSlaDays = 40;
        invalid.HighSlaDays = 30;

        Assert.Throws<ValidationDomainException>(() => RiskScoringEngine.ValidateConfig(invalid));
    }
}
