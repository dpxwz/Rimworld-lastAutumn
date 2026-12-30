using Verse;

namespace LastAutumn;

public enum RebelSpecialCommsKind
{
    None = 0,
    // Archived queued comms (enum values preserved for save compatibility).
    IntroRebelRadio = 1,
    GhostParcelIntact = 2,
    GhostParcelOpened = 3,
    GhostParcelIncomplete = 4,
    WhoIsTheMoleAlert = 5,
    GrayAccompliceSucceeded = 6,
    WhoIsTheMoleSuccess = 7,
    WhoIsTheMoleFailed = 8
}

public sealed class PendingRebelSpecialComms : IExposable
{
    public const string StartNodeId = "start";

    internal static bool IsActiveKind(RebelSpecialCommsKind kind) =>
        kind == RebelSpecialCommsKind.WhoIsTheMoleAlert;

    private RebelSpecialCommsKind kind;
    private string resumeNodeId = StartNodeId;
    private int resumeLineIndex;

    public PendingRebelSpecialComms()
    {
    }

    public PendingRebelSpecialComms(RebelSpecialCommsKind kind)
    {
        this.kind = kind;
        resumeNodeId = StartNodeId;
        resumeLineIndex = 0;
    }

    public RebelSpecialCommsKind Kind => kind;

    public string ResumeNodeId
    {
        get => string.IsNullOrEmpty(resumeNodeId) ? StartNodeId : resumeNodeId;
        set
        {
            string normalized = string.IsNullOrEmpty(value) ? StartNodeId : value;
            if (resumeNodeId != normalized)
            {
                resumeNodeId = normalized;
                resumeLineIndex = 0;
            }
        }
    }

    public int ResumeLineIndex
    {
        get => resumeLineIndex < 0 ? 0 : resumeLineIndex;
        set => resumeLineIndex = value < 0 ? 0 : value;
    }

    public void ExposeData()
    {
        Scribe_Values.Look(ref kind, "kind", RebelSpecialCommsKind.None);
        Scribe_Values.Look(ref resumeNodeId, "resumeNodeId", StartNodeId);
        Scribe_Values.Look(ref resumeLineIndex, "resumeLineIndex", 0);
    }
}
