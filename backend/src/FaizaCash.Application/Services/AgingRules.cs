namespace FaizaDistribution.Application;

/// <summary>Возрастные группы задолженности (Aging Report) по дням просрочки относительно срока оплаты.</summary>
public static class AgingRules
{
    public const string Current = "current", Days1To30 = "1_30", Days31To60 = "31_60", Days61To90 = "61_90", Over90 = "90_plus";
    public static readonly string[] Buckets = [Current, Days1To30, Days31To60, Days61To90, Over90];

    public static int DaysOverdue(DateOnly dueDate, DateOnly today) => Math.Max(0, today.DayNumber - dueDate.DayNumber);

    public static string Bucket(DateOnly dueDate, DateOnly today) => DaysOverdue(dueDate, today) switch
    {
        0 => Current,
        <= 30 => Days1To30,
        <= 60 => Days31To60,
        <= 90 => Days61To90,
        _ => Over90
    };
}
