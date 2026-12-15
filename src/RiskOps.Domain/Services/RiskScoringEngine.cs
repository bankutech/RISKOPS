using RiskOps.Domain.Common;
using RiskOps.Domain.Entities;
using RiskOps.Domain.Enums;

namespace RiskOps.Domain.Services;

public sealed record RiskScoreResult(
    int Likelihood,
    int Severity,
    int CalculatedScore,
    RiskLevel Level,
    int RecommendedSlaDays,
    int ScoringConfigVersion,
    string Explanation);

/// <summary>
/// Deterministic, explainable 5x5 risk scoring engine.
/// Scores are relative prioritization indicators and do not predict insurance losses or financial damage.
/// </summary>
public static class RiskScoringEngine
{
    public const int MinFactor = 1;
    public const int MaxFactor = 5;
    public const int MinScore = 1;
    public const int MaxScore = 25;

    public const string Disclaimer =
        "This score is a deterministic prioritization indicator based on likelihood and severity ratings; " +
        "it does not predict actual insurance losses, claim amounts, or financial damage.";

    private static readonly IReadOnlyDictionary<int, string> LikelihoodLabels = new Dictionary<int, string>
    {
        [1] = "Rare (exceptional circumstances only)",
        [2] = "Unlikely (could occur occasionally)",
        [3] = "Possible (plausible during normal operations)",
        [4] = "Likely (probable without corrective intervention)",
        [5] = "Almost Certain (expected to occur or recurring)"
    };

    private static readonly IReadOnlyDictionary<int, string> SeverityLabels = new Dictionary<int, string>
    {
        [1] = "Insignificant (negligible operational impact)",
        [2] = "Minor (localized disruption, rapid recovery)",
        [3] = "Moderate (notable equipment/facility impact)",
        [4] = "Major (severe operational/property disruption)",
        [5] = "Catastrophic (critical facility-wide exposure)"
    };

    public static void ValidateConfig(RiskScoringConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);

        var errors = new Dictionary<string, string[]>();

        if (config.LowMax < MinScore || config.LowMax >= MaxScore)
            errors["lowMax"] = ["Low maximum threshold must be between 1 and 24."];
        if (config.ModerateMax <= config.LowMax || config.ModerateMax >= MaxScore)
            errors["moderateMax"] = ["Moderate maximum threshold must be greater than Low max and less than 25."];
        if (config.HighMax <= config.ModerateMax || config.HighMax >= MaxScore)
            errors["highMax"] = ["High maximum threshold must be greater than Moderate max and less than 25."];
        if (config.CriticalMin != config.HighMax + 1)
            errors["criticalMin"] = [$"Critical minimum threshold must equal High max + 1 ({config.HighMax + 1}) to avoid gaps or overlaps in 1–25."];

        if (config.LowSlaDays < 1 || config.ModerateSlaDays < 1 || config.HighSlaDays < 1 || config.CriticalSlaDays < 1)
            errors["slaDays"] = ["Recommended SLA days must be positive integers."];

        if (config.CriticalSlaDays > config.HighSlaDays ||
            config.HighSlaDays > config.ModerateSlaDays ||
            config.ModerateSlaDays > config.LowSlaDays)
        {
            errors["slaDays"] = ["Recommended SLA days must be non-decreasing from Critical → High → Moderate → Low."];
        }

        if (errors.Count > 0)
            throw new ValidationDomainException("Invalid risk scoring threshold configuration.", errors);
    }

    public static RiskScoreResult Calculate(int likelihood, int severity, RiskScoringConfig config)
    {
        if (likelihood is < MinFactor or > MaxFactor)
        {
            throw new ValidationDomainException(
                "Likelihood must be an integer between 1 and 5.",
                new Dictionary<string, string[]> { ["likelihood"] = ["Must be between 1 and 5."] });
        }

        if (severity is < MinFactor or > MaxFactor)
        {
            throw new ValidationDomainException(
                "Severity must be an integer between 1 and 5.",
                new Dictionary<string, string[]> { ["severity"] = ["Must be between 1 and 5."] });
        }

        ValidateConfig(config);

        var score = likelihood * severity;
        var (level, rangeLabel, slaDays, actionGuidance) = Classify(score, config);

        var explanation =
            $"Score {score}/25 (Likelihood {likelihood} — {LikelihoodLabels[likelihood]}; " +
            $"Severity {severity} — {SeverityLabels[severity]}) falls within the {level} band ({rangeLabel}) " +
            $"under scoring configuration v{config.Version}. {actionGuidance} " +
            $"Target remediation window: {slaDays} day(s). {Disclaimer}";

        return new RiskScoreResult(
            likelihood,
            severity,
            score,
            level,
            slaDays,
            config.Version,
            explanation);
    }

    public static (RiskLevel Level, string RangeLabel, int SlaDays, string Guidance) Classify(int score, RiskScoringConfig config)
    {
        if (score <= config.LowMax)
        {
            return (
                RiskLevel.Low,
                $"{MinScore}–{config.LowMax}",
                config.LowSlaDays,
                "Maintain routine monitoring and preventive maintenance controls.");
        }

        if (score <= config.ModerateMax)
        {
            return (
                RiskLevel.Moderate,
                $"{config.LowMax + 1}–{config.ModerateMax}",
                config.ModerateSlaDays,
                "Schedule targeted risk reduction during planned maintenance cycles.");
        }

        if (score <= config.HighMax)
        {
            return (
                RiskLevel.High,
                $"{config.ModerateMax + 1}–{config.HighMax}",
                config.HighSlaDays,
                "Prioritize engineering corrective action and management tracking.");
        }

        return (
            RiskLevel.Critical,
            $"{config.CriticalMin}–{MaxScore}",
            config.CriticalSlaDays,
            "Immediate engineering attention, containment, and executive escalation recommended.");
    }
}
