using Verse;

namespace LastAutumn;

public enum KingdomSpecialCommsKind
{
    None = 0,
    DeserterCompleted = 1,
    DeserterFailed = 2,
    DeserterExpired = 3,
    IntroHazelnut = 4,
    IntroMetaHints = 5,
    RebelContact = 6,
    RoyalHearingHints = 7,
    SnowpiercerCompleted = 8,
    ConcealmentBelowHalf = 9,
    DoubleAgentProbe = 10,
    Chapter4DeadManSwitch = 11
}

public enum RebelContactChoice
{
    None = 0,
    CutOff = 1,
    Accepted = 2,
    Declined = 3
}

public sealed class PendingKingdomSpecialComms : IExposable
{
    public const string StartNodeId = "start";
    public const string DeserterCompletedRetryNodeId = "deserter_completed_retry";
    public const string IntroMetaHintsDetailNodeId = "intro_meta_hints_detail";
    public const string RebelContactOfferNodeId = "rebel_contact_offer";

    private KingdomSpecialCommsKind kind;
    private string subjectName;
    private Gender subjectGender = Gender.Female;
    private string resumeNodeId = StartNodeId;
    private int resumeLineIndex;

    public PendingKingdomSpecialComms()
    {
    }

    public PendingKingdomSpecialComms(KingdomSpecialCommsKind kind, string subjectName = null,
        Gender subjectGender = Gender.Female)
    {
        this.kind = kind;
        this.subjectName = subjectName;
        this.subjectGender = subjectGender;
        resumeNodeId = StartNodeId;
        resumeLineIndex = 0;
    }

    public KingdomSpecialCommsKind Kind => kind;
    public string SubjectName => subjectName ?? string.Empty;
    public Gender SubjectGender => subjectGender;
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

    public string SubjectPronoun =>
        (subjectGender == Gender.Female
            ? "LastAutumn_SpecialComms_SubjectFemale"
            : "LastAutumn_SpecialComms_SubjectMale").Translate().RawText;

    public string ObjectivePronoun =>
        (subjectGender == Gender.Female
            ? "LastAutumn_SpecialComms_ObjectiveFemale"
            : "LastAutumn_SpecialComms_ObjectiveMale").Translate().RawText;

    public string SubjectPronounCap =>
        (subjectGender == Gender.Female
            ? "LastAutumn_SpecialComms_SubjectFemaleCap"
            : "LastAutumn_SpecialComms_SubjectMaleCap").Translate().RawText;

    public void ExposeData()
    {
        Scribe_Values.Look(ref kind, "kind", KingdomSpecialCommsKind.None);
        Scribe_Values.Look(ref subjectName, "subjectName");
        Scribe_Values.Look(ref subjectGender, "subjectGender", Gender.Female);
        Scribe_Values.Look(ref resumeNodeId, "resumeNodeId", StartNodeId);
        Scribe_Values.Look(ref resumeLineIndex, "resumeLineIndex", 0);
    }
}
