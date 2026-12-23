using OrderQuality.Models;
using OrderQuality.Services;

namespace OrderQuality.ViewModels;

public class Report
{
    public Upload Upload { get; }
    public int ProblemMessages { get; }
    public int FullyPassed { get; }
    public int Incomplete { get; }
    public int Orders { get; }
    public int ProblemOrders { get; }
    public int WithoutId { get; }
    public int Violations { get; }
    public double MessageRate { get; }
    public DateTime? FirstMessageUtc { get; }
    public DateTime? LastMessageUtc { get; }
    public bool UsesNewRules { get; }
    public List<RuleStats> Rules { get; } = new();

    public Report(Upload upload)
    {
        Upload = upload;
        FirstMessageUtc = upload.Messages.Select(m => m.SentUtc).Min();
        LastMessageUtc = upload.Messages.Select(m => m.SentUtc).Max();
        UsesNewRules = upload.Messages.Any(m => m.Results.Any(r => r.Rule == OrderChecks.Format));
        var orders = new HashSet<string>();
        var affected = new HashSet<string>();
        foreach (var message in upload.Messages)
        {
            string outcome = ReviewOutcome.Get(message.Results);
            bool hasError = outcome == ReviewOutcome.Failed;
            Violations += message.Results.Count(check => check.Outcome == Outcome.Failed);
            if (hasError)
            {
                ProblemMessages++;
            }
            else if (outcome == ReviewOutcome.Unknown)
            {
                Incomplete++;
            }
            else if (outcome == ReviewOutcome.Passed)
            {
                FullyPassed++;
            }
            if (message.OrderId == null)
            {
                WithoutId++;
                continue;
            }
            orders.Add(message.OrderId);
            if (hasError)
            {
                affected.Add(message.OrderId);
            }
        }
        Orders = orders.Count;
        ProblemOrders = affected.Count;
        MessageRate = upload.Messages.Count == 0 ? 0 : 100.0 * ProblemMessages / upload.Messages.Count;
        foreach (string rule in OrderChecks.Rules)
        {
            Rules.Add(CountRule(upload.Messages, rule));
        }
    }

    private static RuleStats CountRule(ICollection<OrderMessage> messages, string name)
    {
        var stats = new RuleStats { Name = name };
        foreach (var message in messages)
        {
            switch (ReviewOutcome.Get(message.Results.Where(check => check.Rule == name)))
            {
                case ReviewOutcome.Failed:
                    stats.Failed++;
                    break;
                case ReviewOutcome.Unknown:
                    stats.Unknown++;
                    break;
                case ReviewOutcome.Passed:
                    stats.Passed++;
                    break;
                default:
                    stats.NotApplicable++;
                    break;
            }
        }
        return stats;
    }
}
