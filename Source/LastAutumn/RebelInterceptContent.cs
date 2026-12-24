using Verse;

namespace LastAutumn;

internal static class RebelInterceptContent
{
    // Keep template IDs stable across languages and across saves.
    private static readonly string[] Subjects =
    {
        "0412", "6618", "3101", "3102", "3103", "3104", "3105", "3106", "3401", "3402", "3403", "3404", "3405", "3406", "3501", "3502", "3503", "3504", "3505"
    };
    private static readonly string[] Sites = { "0740", "0619", "3201", "3202", "3203", "3204" };
    private static readonly string[] Instructions = { "3301", "3302", "3303", "3304" };

    public static void Fill(RebelInterceptMessage m)
    {
        m.Template = m.Channel switch
        {
            InterceptChannel.CH02 => Rand.Range(0, 8),
            InterceptChannel.CH05 => Rand.Range(8, 14),
            _ => Rand.Range(14, Subjects.Length)
        };
        m.Words.Add(Subjects[m.Template]);
        m.Words.Add(Sites[Rand.Range(0, Sites.Length)]);
        m.Words.Add(Instructions[Rand.Range(0, Instructions.Length)]);
        m.Words.Add(m.Channel switch
        {
            InterceptChannel.CH02 => "0104",
            InterceptChannel.CH05 => "3603",
            _ => "3602"
        });
        m.Words.Add("3099");
        if (m.Channel == InterceptChannel.CH07)
            m.Words.AddRange(new[] { "5502", "380" + Rand.Range(1, 5), "390" + Rand.Range(1, 5), "3601", "7733" });
    }
}
