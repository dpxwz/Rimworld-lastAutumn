using Verse;

namespace LastAutumn;

public enum KingdomSpecialCommsKind
{
    None = 0,
    DeserterCompleted = 1,
    DeserterFailed = 2,
    DeserterExpired = 3
}

public sealed class PendingKingdomSpecialComms : IExposable
{
    public const string StartNodeId = "start";
    public const string DeserterCompletedRetryNodeId = "deserter_completed_retry";

    private KingdomSpecialCommsKind kind;
    private string subjectName;
    private Gender subjectGender = Gender.Female;
    private string resumeNodeId = StartNodeId;

    public PendingKingdomSpecialComms()
    {
    }

    public PendingKingdomSpecialComms(KingdomSpecialCommsKind kind, string subjectName, Gender subjectGender)
    {
        this.kind = kind;
        this.subjectName = subjectName;
        this.subjectGender = subjectGender;
        resumeNodeId = StartNodeId;
    }

    public KingdomSpecialCommsKind Kind => kind;
    public string SubjectName => subjectName ?? string.Empty;
    public Gender SubjectGender => subjectGender;
    public string ResumeNodeId
    {
        get => string.IsNullOrEmpty(resumeNodeId) ? StartNodeId : resumeNodeId;
        set => resumeNodeId = string.IsNullOrEmpty(value) ? StartNodeId : value;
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
    }
}
