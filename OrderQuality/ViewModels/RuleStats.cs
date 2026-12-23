namespace OrderQuality.ViewModels;

public class RuleStats
{
    public string Name { get; set; } = "";
    public int Failed { get; set; }
    public int Passed { get; set; }
    public int Unknown { get; set; }
    public int NotApplicable { get; set; }

    public double? Rate
    {
        get
        {
            if (Passed + Failed == 0)
            {
                return null;
            }
            return 100.0 * Failed / (Passed + Failed);
        }
    }
}
