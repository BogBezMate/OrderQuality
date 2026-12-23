using OrderQuality.Models;

namespace OrderQuality.ViewModels;

public static class ReviewOutcome
{
    public const string Failed = "failed";
    public const string Unknown = "unknown";
    public const string Passed = "passed";
    public const string NotApplicable = "not-applicable";

    public static string Get(IEnumerable<RuleResult> checks)
    {
        bool passed = false;
        bool unknown = false;
        foreach (var check in checks)
        {
            if (check.Outcome == Outcome.Failed)
            {
                return Failed;
            }
            if (check.Outcome == Outcome.Unknown)
            {
                unknown = true;
            }
            if (check.Outcome == Outcome.Passed)
            {
                passed = true;
            }
        }
        if (unknown)
        {
            return Unknown;
        }
        return passed ? Passed : NotApplicable;
    }

    public static string Label(string outcome)
    {
        return outcome switch
        {
            Failed => "Нарушено",
            Unknown => "Не проверено",
            Passed => "Пройдено",
            NotApplicable => "Не применимо",
            _ => "Все результаты"
        };
    }

    public static string Color(string outcome)
    {
        return outcome switch
        {
            Failed => "red",
            Unknown => "amber",
            Passed => "green",
            _ => "muted"
        };
    }
}
