using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace LastAutumn;

public sealed partial class Dialog_RebelIntercept
{
    private InterceptMessage selected;
    private int tab;
    private Vector2 listScroll, workspaceScroll;
    private static string T(string key) => ("LastAutumn_"+key).Translate();

    private static void Line(Rect r,string text,Color color,TextAnchor align=TextAnchor.MiddleLeft)
    {
        GUI.color=color;
        Text.Anchor=align;
        Widgets.Label(r,text);
        GUI.color=Color.white;
        Text.Anchor=TextAnchor.UpperLeft;
    }

    private void ReturnToList()
    {
        tab = LastAutumnRebelIntel.Tab(selected);
        selected=null;
        highGainEnabled=false;
        listScroll=Vector2.zero;
    }

    private void DrawOverview(Rect r,LastAutumnRebelIntel intel)
    {
        float w=r.width/4;
        for(int i=0;i<4;i++)
        {
            GUI.color=i==tab?ActiveBlueColor:Color.white;
            if(Widgets.ButtonText(new Rect(r.x+i*w,r.y,w-5,34),T("Desk"+i)+(i==3?"":$"  ({intel.Count(i)})")))
            {
                tab=i;
                listScroll=codebookScroll=Vector2.zero;
            }
        }
        GUI.color=Color.white;
        var area=new Rect(r.x,r.y+44,r.width,r.height-84);
        if(tab==3) DrawCodebookPanel(area,intel);
        else
        {
            int count=intel.Count(tab);
            if(count==0) Line(area,T("Empty"+tab),TextMutedColor,TextAnchor.MiddleCenter);
            float width=area.width-18;
            Widgets.BeginScrollView(area,ref listScroll,new Rect(0,0,width,count*82));
            float y=0;
            InterceptMessage open=null, discard=null;
            foreach(var p in intel.Packets)
            {
                if(LastAutumnRebelIntel.Tab(p)!=tab) continue;
                Color c=p.channel==7?TextRedColor:p.channel==5?TextWarningColor:TextSuccessColor;
                Widgets.DrawBoxSolidWithOutline(new Rect(0,y,width,74),PanelBgColor,SubBorderColor);
                Line(new Rect(12,y+5,width-220,29),$"{p.Name}   #{p.InterceptId:000}    {T("Tier"+p.channel)}    +{p.RewardIntel} INTEL",c);
                string sub=tab==0?p.Band+"   "+T("Left")+p.Remaining.ToStringTicksToPeriod():
                    tab==1?$"DTG {p.DtgStamp}   {p.Band}":InterceptMessage.Label(p.PlainGroups[1])+"   "+p.Summary;
                Text.Font=GameFont.Tiny;
                Line(new Rect(12,y+33,width-220,38),sub,TextNormalColor);
                Text.Font=GameFont.Small;
                if(tab==1 && Widgets.ButtonText(new Rect(width-205,y+21,70,32),T("Drop"))) discard=p;
                bool full=tab==0 && intel.Full;
                if(Widgets.ButtonText(new Rect(width-127,y+21,116,32),T(full?"Full":"Open"+tab)) && !full) open=p;
                y+=82;
            }
            Widgets.EndScrollView();
            if(discard!=null) Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(T("ConfirmDrop"),()=>intel.Discard(discard)));
            if(open!=null)
            {
                selected=open;
                SyncStageWithActiveMessage();
            }
        }
        Line(new Rect(r.x,r.yMax-34,r.width,32),
            $"{T("Desk1")} {intel.Count(1)}/5      {T("Desk3")} {intel.KnownCodeCount}/{LastAutumnRebelIntel.AllCodebookEntries.Length}      "+
            "LastAutumn_RebelIntercept_DecryptedCount".Translate(intel.TotalDecryptedCount),TextMutedColor);
    }

    private void DrawReport(Rect r,InterceptMessage p,LastAutumnRebelIntel intel)
    {
        Text.Font=GameFont.Tiny;
        Widgets.DrawBoxSolidWithOutline(new Rect(r.x,r.y,r.width,150),DeepBoxBgColor,TextSuccessColor);
        float y=r.y+6;
        void Row(string text,Color color,float h)
        {
            Line(new Rect(r.x+8,y,r.width-16,h),text,color);
            y+=h;
        }
        Row(p.channel==2?$"IND LOG-{p.InterceptId:000}   |   KEY: {p.Key4}   |   BATCH: {p.BatchRefCode}":Header(p),TextMutedColor,22);
        string TranslateRow(IReadOnlyList<string> codes)
        {
            var words=new List<string>();
            foreach(string k in codes) words.Add($"[{k} {intel.LookupCode(k).DisplayLabel}]");
            return string.Join(" → ",words);
        }
        Row((p.channel==7?"A  ":"")+TranslateRow(p.PlainGroups),TextSuccessColor,44);
        if(p.channel==7) Row("B  "+TranslateRow(p.second),TextWarningColor,44);
        Row(T(p.SolvedByColonist?"RebelIntercept_ResultAutoNote":p.channel==2?"RebelIntercept_ResultManualNote":"Filed"),TextNormalColor,30);
        y=r.y+155;
        Text.Font=GameFont.Small;
        Row(T("ReportTitle")+InterceptMessage.Label(p.PlainGroups[1]),TextWarningColor,28);
        Row(p.Summary,TextNormalColor,66);
        Row(T("Added")+(string.IsNullOrEmpty(p.learned)?"—":p.learned),TextSuccessColor,30);
        Row(T("NextWave")+intel.Next.ToStringTicksToPeriod(),TextMutedColor,30);
        if(Widgets.ButtonText(new Rect(r.x,y,220,32),T("Overview"))) ReturnToList();
    }

    private static string Header(InterceptMessage p) => p.channel==5 ?
        $"[ART-03] DTG {p.DtgStamp}  GRP 05  IND RTR-II  MODE:CW" :
        $"[INT-99] DTG {p.DtgStamp}  GRP 05x2  IND V-99 (DUPLICATE!)";

    private void DrawBoard(Rect rect,InterceptMessage p)
    {
        Widgets.DrawBoxSolidWithOutline(rect,PanelBgColor,SubBorderColor);
        Rect r=rect.ContractedBy(8);
        Text.Font=GameFont.Tiny;
        Line(new Rect(r.x,r.y,r.width*.66f,22),Header(p),TextNormalColor);
        Line(new Rect(r.x+r.width*.66f,r.y,r.width*.34f,22),T("Badge"+p.channel),TextWarningColor,TextAnchor.MiddleRight);
        Line(new Rect(r.x,r.y+22,r.width,40),T("Brief"+p.channel),TextMutedColor);
        var board=new Rect(r.x,r.y+64,r.width,332);
        if(p.channel==5) DrawRotors(board,p);
        else DrawTwin(board,p);
        float y=r.y+402;
        if(Widgets.ButtonText(new Rect(r.x,y,125,28),T("RebelIntercept_BackToSpectrum")))
        {
            stage=InterceptStage.Spectrum;
            captureProgress=0;
        }
        if(Widgets.ButtonText(new Rect(r.x+132,y,176,28),T("RebelIntercept_HintButton")))
        {
            LastAutumnRebelIntel.DrainConcealment(LastAutumnRebelIntel.HintConcealmentPenalty);
            feedbackIsError=false;
            feedbackText=p.channel==5?T("Hint5")+" "+string.Join("-",p.targets)+"  "+Pairs(p.wiring):T("Hint7")+" "+string.Join(" / ",p.PlainGroups);
        }
        if(Prefs.DevMode && Widgets.ButtonText(new Rect(r.x+318,y,r.width-318,28),T("RebelIntercept_ColonistAutoButton")))
            Finish(p,true,true);
        if(!string.IsNullOrEmpty(feedbackText))
            Line(new Rect(r.x,y+31,r.width,40),feedbackText,feedbackIsError?TextRedColor:TextSuccessColor);
        Text.Font=GameFont.Small;
    }

    private void Finish(InterceptMessage p,bool ok,bool auto=false)
    {
        if(ok)
        {
            lastEarnedIntel=IntelTracker.Complete(p,auto);
            stage=InterceptStage.Result;
            SoundDefOf.Tick_High.PlayOneShotOnCamera();
        }
        else
        {
            LastAutumnRebelIntel.DrainConcealment(LastAutumnRebelIntel.WrongKeyConcealmentPenalty);
            feedbackIsError=true;
            feedbackText=T("Wrong"+p.channel);
        }
    }

    private static string Pairs(string links)
    {
        string result="";
        for(int i=0;i<links.Length;i+=2) result+=$"  {links[i]} ↔ {links[i+1]}";
        return result;
    }

    private static bool Linked(string links,string pair)
    {
        int i=links.IndexOf(pair[0]);
        return i>=0 && links[i^1]==pair[1];
    }

    private void DrawRotors(Rect r,InterceptMessage p)
    {
        float w=r.width/5;
        bool ok=p.links.Length==4;
        for(int i=0;i<5;i++)
        {
            bool dial=i<3;
            string pair=dial?"":p.wiring.Substring((i-3)*2,2);
            bool match=dial?p.wheels[i]==p.targets[i]:Linked(p.links,pair);
            ok &= match;
            float x=r.x+w*i;
            var c=match?TextSuccessColor:dial?TextRedColor:TextWarningColor;
            Widgets.DrawBoxSolidWithOutline(new Rect(x,r.y,w-4,78),DeepBoxBgColor,c);
            void Card(int dy,string str,Color col) => Line(new Rect(x+2,r.y+dy,w-8,23),str,col,TextAnchor.MiddleCenter);
            Card(1,$"#{i+1}  {T("Tape")} {p.CipherGroups[i]}",TextMutedColor);
            Card(25,match?p.PlainGroups[i]:dial?(p.wheels[i]<p.targets[i]?"▲":"▼")+new[]{" II"," I"," III"}[i]:Pairs(pair),c);
            Card(49,match?IntelTracker.LookupCode(p.PlainGroups[i]).DisplayLabel:T(dial?"Bad":"Offset"),c);
        }
        float y=r.y+84;
        float half=(r.width-10)/2;
        float b=r.x+half+10;
        Widgets.DrawBoxSolidWithOutline(new Rect(r.x,y,half,236),DeepBoxBgColor,SubBorderColor);
        Line(new Rect(r.x+6,y,half-164,46),T("StepA"),ActiveBlueColor);
        if(!p.screened && Widgets.ButtonText(new Rect(r.x+half-156,y+6,151,32),T("Sweep")))
        {
            p.screened=true;
            LastAutumnRebelIntel.DrainConcealment(.04f);
            feedbackText=T("Swept");
            feedbackIsError=false;
        }
        for(int i=0;i<3;i++)
        {
            float x=r.x+half/2-106+i*78;
            Line(new Rect(x,y+46,56,22),T("Wheel")+new[]{" II"," I"," III"}[i],TextMutedColor,TextAnchor.MiddleCenter);
            Widgets.DrawBoxSolidWithOutline(new Rect(x,y+97,56,32),PanelBgColor,SubBorderColor);
            Text.Font=GameFont.Small;
            Line(new Rect(x,y+97,56,32),p.wheels[i].ToString(),TextWarningColor,TextAnchor.MiddleCenter);
            Text.Font=GameFont.Tiny;
            for(int j=0;j<2;j++)
                if(Widgets.ButtonText(new Rect(x,y+69+62*j,56,26),j==0?"▲":"▼"))
                {
                    p.wheels[i]=(p.wheels[i]+(j==0?1:9))%10;
                    SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
                }
        }
        Widgets.DrawBoxSolidWithOutline(new Rect(r.x+5,y+163,half-10,68),PanelBgColor,SubBorderColor);
        Line(new Rect(r.x+10,y+164,half-20,24),T("Candidates"),TextNormalColor);
        if(!p.screened) Line(new Rect(r.x+10,y+188,half-20,42),T("NoSweep"),TextMutedColor);
        if(p.screened)
            for(int i=0;i<3;i++)
            {
                int n=p.candidates[i];
                int[] digits={n/100,n/10%10,n%10};
                GUI.color=p.wheels[0]*100+p.wheels[1]*10+p.wheels[2]==n?TextSuccessColor:Color.white;
                if(Widgets.ButtonText(new Rect(r.x+10+i*(half-16)/3,y+193,(half-22)/3,30),string.Join(" - ",digits)))
                    p.wheels=new List<int>(digits);
                GUI.color=Color.white;
            }
        Widgets.DrawBoxSolidWithOutline(new Rect(b,y,half,236),DeepBoxBgColor,SubBorderColor);
        Line(new Rect(b+6,y,half-124,46),T("StepB"),TextWarningColor);
        if(Widgets.ButtonText(new Rect(b+half-112,y+6,106,32),T("ClearWires"))) {p.links="";p.socket=-1;}
        Line(new Rect(b+6,y+46,half-12,44),T("PlugHelp"),TextMutedColor);
        for(int i=0;i<10;i++)
        {
            int index=p.links.IndexOf((char)('0'+i));
            GUI.color=p.socket==i?TextWarningColor:index<0?Color.white:index<2?ActiveBlueColor:index<4?TextSuccessColor:TextRedColor;
            if(Widgets.ButtonText(new Rect(b+10+(i%5)*(half-16)/5,y+94+(i/5)*37,(half-36)/5,32),i.ToString()))
            {
                if(index>=0) {p.links=p.links.Remove(index/2*2,2);p.socket=-1;}
                else if(p.socket==i) p.socket=-1;
                else if(p.socket<0 && p.links.Length<6) p.socket=i;
                else if(p.socket>=0) {p.links+=p.socket.ToString()+i;p.socket=-1;}
                SoundDefOf.Click.PlayOneShotOnCamera();
            }
            GUI.color=Color.white;
        }
        Widgets.DrawBoxSolidWithOutline(new Rect(b+5,y+174,half-10,56),PanelBgColor,SubBorderColor);
        Line(new Rect(b+9,y+176,half-123,50),p.links==""?T("NoWires"):Pairs(p.links),TextWarningColor);
        if(Widgets.ButtonText(new Rect(r.xMax-110,y+185,100,34),T("Submit5"))) Finish(p,ok);
    }

    private static void Fill(InterceptMessage p,int slot,string value)
    {
        int i=slot%5;
        p.guesses[slot]=value;
        bool a=slot<5;
        p.guesses[a?i+5:i]=value==(a?p.PlainGroups[i]:p.second[i])?(a?p.second[i]:p.PlainGroups[i]):"";
    }

    private void DrawTwin(Rect r,InterceptMessage p)
    {
        Line(new Rect(r.x,r.y,r.width*.48f,29),T("Venona"),TextRedColor);
        Line(new Rect(r.x+r.width*.48f,r.y,r.width*.52f,29),T("TwinHelp"),TextMutedColor,TextAnchor.MiddleRight);
        float w=r.width/5;
        bool ok=true;
        for(int i=0;i<5;i++)
        {
            float x=r.x+i*w;
            bool done=p.guesses[i]==p.PlainGroups[i] && p.guesses[i+5]==p.second[i];
            ok &= done;
            Widgets.DrawBoxSolidWithOutline(new Rect(x,r.y+32,w-4,200),done?SuccessBgTint:DeepBoxBgColor,done?TextSuccessColor:SubBorderColor);
            Line(new Rect(x,r.y+33,w-4,20),T("Column")+(i+1)+(done?" ✓":""),done?TextSuccessColor:TextNormalColor,TextAnchor.MiddleCenter);
            for(int j=0;j<2;j++)
            {
                int slot=i+5*j;
                float y=r.y+54+j*87;
                Color c=j==0?ActiveBlueColor:TextWarningColor;
                Line(new Rect(x+6,y,w-12,20),T("Tape")+(j==0?" A  "+p.CipherGroups[i]:" B  "+p.tape[i]),c);
                Rect field=new Rect(x+6,y+21,w-16,28);
                if(Event.current.type==EventType.MouseDown && field.Contains(Event.current.mousePosition)) p.focus=slot;
                if(p.focus==slot) Widgets.DrawBoxSolid(field.ExpandedBy(2),c);
                if(j==1) Widgets.DrawBoxSolid(new Rect(x+5,y-3,w-14,1),SubBorderColor);
                string old=p.guesses[slot];
                string v=SanitizeDigits(Widgets.TextField(field,old),4);
                if(old!=v) {p.focus=slot;Fill(p,slot,v);}
                var lookup=IntelTracker.LookupCode(v);
                Line(new Rect(x+4,y+51,w-10,35),v.Length<4?T("Probe"):lookup.DisplayLabel,
                    v.Length<4?TextMutedColor:done?TextSuccessColor:lookup.IsValid?TextWarningColor:TextRedColor,TextAnchor.MiddleCenter);
            }
        }
        Line(new Rect(r.x,r.y+234,170,26),T("Quick"),TextMutedColor);
        var refs=new List<string>{"0215","5502","1440","0308","1024","0619","1299","4017","3099"};
        foreach(string k in new[]{p.second[1],p.second[2],p.PlainGroups[3]})
            if(!refs.Contains(k)) refs.Add(k);
        float cell=(r.width-148)/4;
        for(int i=0;i<refs.Count;i++)
        {
            string code=refs[i];
            var clue=new Rect(r.x+(i%4)*cell,r.y+260+(i/4)*24,cell-3,23);
            string label=code+" "+IntelTracker.LookupCode(code).DisplayLabel;
            TooltipHandler.TipRegion(clue,label);
            if(Widgets.ButtonText(clue,label.Truncate(clue.width-8))) Fill(p,p.focus,code);
        }
        if(Widgets.ButtonText(new Rect(r.xMax-145,r.y+271,143,38),T("Submit7"))) Finish(p,ok);
    }
}
