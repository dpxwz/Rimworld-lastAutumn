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
    private int tab, archivePage;
    private const int PageSize = 20;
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
                archivePage=0;
                listScroll=codebookScroll=Vector2.zero;
            }
        }
        GUI.color=Color.white;
        var area=new Rect(r.x,r.y+44,r.width,r.height-84);
        if(tab==3) DrawCodebookPanel(area,intel);
        else
        {
            int count=intel.Count(tab);
            int skip = 0;
            if (tab == 2 && count > PageSize)
            {
                int pages = (count + PageSize - 1) / PageSize;
                archivePage = Math.Clamp(archivePage, 0, pages - 1);
                float center = area.center.x;
                if (archivePage > 0 && Widgets.ButtonText(new Rect(center-150, area.y, 80, 26), T("Newer")))
                {
                    archivePage--;
                    listScroll = Vector2.zero;
                }
                if (archivePage+1 < pages && Widgets.ButtonText(new Rect(center+70, area.y, 80, 26), T("Older")))
                {
                    archivePage++;
                    listScroll = Vector2.zero;
                }
                Line(new Rect(center-64, area.y, 128, 26), $"{archivePage+1} / {pages}", TextNormalColor, TextAnchor.MiddleCenter);
                area.yMin += 32;
                skip = archivePage * PageSize;
                count = Math.Min(PageSize, count - skip);
            }
            if(count==0) Line(area,T("Empty"+tab),TextMutedColor,TextAnchor.MiddleCenter);
            float width=area.width-18;
            Widgets.BeginScrollView(area,ref listScroll,new Rect(0,0,width,count*82));
            float y=0;
            InterceptMessage open=null, discard=null;
            foreach(var p in intel.Packets)
            {
                if(LastAutumnRebelIntel.Tab(p)!=tab) continue;
                if (skip > 0) { skip--; continue; }
                if (y >= count*82) break;
                Color c=!p.Captured?ActiveBlueColor:p.channel==7?TextRedColor:p.channel==5?TextWarningColor:TextSuccessColor;
                Widgets.DrawBoxSolidWithOutline(new Rect(0,y,width,74),PanelBgColor,SubBorderColor);
                string title, sub;
                if (!p.Captured)
                {
                    title = p.DiscoveryName;
                    sub = T("Left") + p.Remaining.ToStringTicksToPeriod() + "    " + "LastAutumn_RecordedBlocks".Translate(p.Recorded);
                }
                else
                {
                    string reward = p.Solved ? $"+{p.credited} INTEL" : "LastAutumn_RewardCap".Translate(p.RewardIntel).ToString();
                    title = $"{p.Name}   #{p.InterceptId:000}    {T("Tier"+p.channel)}    {reward}";
                    sub = p.Solved ? intel.ReportStatus(p)+"   "+intel.Report(p) : $"DTG {p.DtgStamp}   {p.Band}";
                }
                Line(new Rect(12,y+5,width-220,29),title,c);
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
            $"{T("Desk1")} {intel.Count(1)}/5      {T("Desk3")} {intel.KnownCodeCount}      "+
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
        Row($"{p.ChannelCode}  #{p.InterceptId:000}   DTG {p.DtgStamp}    {intel.ReportStatus(p)}",TextSuccessColor,22);
        string TranslateRow(IReadOnlyList<string> codes)
        {
            var words = new List<string>();
            foreach (string k in codes) words.Add($"[{k} {intel.ReadGroup(k)}]");
            return string.Join("  ",words);
        }
        Row((p.channel==7?"A  ":"")+TranslateRow(p.PlainGroups),TextNormalColor,52);
        if(p.channel==7) Row("B  "+TranslateRow(p.second),TextNormalColor,52);
        y=r.y+155;
        Text.Font=GameFont.Small;
        Row(T("ReportTitle"),TextWarningColor,28);
        Row(intel.Report(p),TextNormalColor,60);
        Row(T("ReportNote"),TextMutedColor,56);
        Row(T("WatchStatus"), TextMutedColor, 32);
        if (Widgets.ButtonText(new Rect(r.x,y,180,32),T("Overview"))) ReturnToList();
        if (intel.Readable(p) < p.GroupTotal)
        {
            Rect request = new Rect(r.x+190,y,r.width-190,32);
            TooltipHandler.TipRegion(request,T("ResearchHelp"));
            if (Widgets.ButtonText(request,"LastAutumn_Research".Translate(LastAutumnRebelIntel.ResearchCost)))
            {
                feedbackIsError = !intel.ResearchArchive(p);
                feedbackText = feedbackIsError ? T("NoIntel") : T("FileUpdated");
            }
        }
        if (!string.IsNullOrEmpty(feedbackText))
            RowFeedback(new Rect(r.x,y+36,r.width,36));
    }

    private void RowFeedback(Rect r) =>
        Line(r,feedbackText,feedbackIsError?TextRedColor:TextSuccessColor);

    private static string Header(InterceptMessage p) => p.channel==5 ?
        $"[ART-03] DTG {p.DtgStamp}  GRP 05  IND RTR-II  MODE:CW" :
        $"[INT-99] DTG {p.DtgStamp}  GRP 05x2  IND V-99";

    private void DrawBoard(Rect rect,InterceptMessage p)
    {
        Widgets.DrawBoxSolidWithOutline(rect,PanelBgColor,SubBorderColor);
        Rect r=rect.ContractedBy(8);
        Text.Font=GameFont.Tiny;
        Line(new Rect(r.x,r.y,r.width*.66f,22),Header(p),TextNormalColor);
        Line(new Rect(r.x+r.width*.66f,r.y,r.width*.34f,22),T("Badge"+p.channel),TextWarningColor,TextAnchor.MiddleRight);
        float y;
        if (p.channel == 5)
        {
            DrawRotors(new Rect(r.x, r.y + 22, r.width, 403), p);
            y = r.y + 430;
        }
        else
        {
            Line(new Rect(r.x,r.y+22,r.width,40),T("Brief7"),TextMutedColor);
            DrawTwin(new Rect(r.x,r.y+64,r.width,332),p);
            y = r.y + 402;
        }
        if(Widgets.ButtonText(new Rect(r.x,y,125,28),T("RebelIntercept_BackToSpectrum")))
        {
            stage=InterceptStage.Spectrum;
            captureProgress=p.RecordedFraction;
        }
        if(Widgets.ButtonText(new Rect(r.x+132,y,240,28),HintButton(p))) ShowHint(p);
        if(!string.IsNullOrEmpty(feedbackText))
            RowFeedback(new Rect(r.x,y+31,r.width,r.yMax-y-31));
        Text.Font=GameFont.Small;
    }

    private string HintButton(InterceptMessage p)
    {
        if (p.hintUsed) return T("ReviewHint");
        int price = IntelTracker.HintCost(p);
        return price == 0 ? T("FreeHint") : "LastAutumn_RebelIntercept_HintButton".Translate(price).ToString();
    }

    private static string HintText(InterceptMessage p)
    {
        if (p.channel == 2 && p.routeSlip)
            return T(p.Site == "8119" || p.Site == "8120" || p.Site == "0740" || p.Site == "0619" ? "RouteStation" : "RouteField");
        if (p.channel == 2)
            return T(p.Order == "8123" || p.Order == "8124" ? "NightShift" : "DayShift");
        if (p.channel == 5)
            return "LastAutumn_Hint5".Translate(p.targets[0] + p.targets[1] + p.targets[2]);
        return "LastAutumn_Hint7".Translate(p.CipherGroups[2]);
    }

    private void ShowHint(InterceptMessage p)
    {
        feedbackIsError = !IntelTracker.RequestHint(p);
        feedbackText = feedbackIsError ? T("NoIntel") : HintText(p);
    }

    private void ArchiveIntercept(InterceptMessage p)
    {
        if (!IntelTracker.TryComplete(p)) return;
        archivePage = 0;
        feedbackText = null;
        stage = InterceptStage.Result;
        SoundDefOf.Tick_High.PlayOneShotOnCamera();
    }

    private void Finish(InterceptMessage p,bool ok)
    {
        if(ok)
        {
            ArchiveIntercept(p);
        }
        else
        {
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

    private static readonly string[] WheelPairs = { "II + I", "I + III", "III + II" };
    private static readonly Color SecondLeadColor = new Color(.85f, .66f, 1f);
    private static Color LeadColor(int lead) => lead == 0 ? ActiveBlueColor : SecondLeadColor;

    private void DrawCalibration(Rect r, InterceptMessage p)
    {
        int aligned = 0, readable = 0;
        var intel = IntelTracker;
        float w = (r.width + 5) / InterceptMessage.GroupCount;
        for (int i = 0; i < InterceptMessage.GroupCount; i++)
        {
            var card = p.ReadCalibration(i);
            bool connected = card.code != null;
            var lookup = intel.LookupCode(card.code);
            if (card.Aligned)
            {
                aligned++;
                if (lookup.IsKnown) readable++;
            }

            Rect box = new Rect(r.x + i*w, r.y+29, w-5, r.height-29);
            Color ink = card.Aligned ? TextSuccessColor : connected ? TextWarningColor : TextMutedColor;
            Widgets.DrawBoxSolidWithOutline(box, card.Aligned ? SuccessBgTint : DeepBoxBgColor,
                card.Aligned ? TextSuccessColor : SubBorderColor);
            Widgets.DrawBoxSolid(new Rect(box.x, box.y, box.width, 3), ink);
            void Row(int top, int height, string label, Color color) =>
                Line(new Rect(box.x+2,box.y+top,box.width-4,height), label, color, TextAnchor.MiddleCenter);
            void Meter(int top, string label, int value, int required)
            {
                string current = value < 0 ? "—" : value.ToString();
                Row(top, 19, $"{label} {current} / {required}", value == required ? TextSuccessColor : TextNormalColor);
            }

            Row(4, 18, $"#{i+1}   {T("Tape")} {p.CipherGroups[i]}", TextMutedColor);
            if (i < 3)
            {
                Row(24, 21, WheelPairs[i], ActiveBlueColor);
                Meter(46, T("WireSum"), card.sum, card.targetSum);
            }
            else
            {
                int k = 2 * card.lead;
                Row(21, 18, connected ? $"{p.links[k]} ↔ {p.links[k+1]}" : T("OpenLead"),
                    connected ? LeadColor(card.lead) : TextMutedColor);
                Meter(39, T("WireSum"), card.sum, card.targetSum);
                Meter(57, T("WireGap"), card.gap, card.targetGap);
            }
            Text.Font = GameFont.Small;
            Row(76, 25, card.code ?? "----", ink);
            Text.Font = GameFont.Tiny;
            string word = connected ? lookup.DisplayLabel : T("AwaitLead");
            Row(100, 31, word.Truncate(box.width-6), lookup.IsKnown ? TextNormalColor : TextMutedColor);
            TooltipHandler.TipRegion(box, word + "\n" + T(card.Aligned ? "CardAligned" : "CardTrial"));
        }

        bool ready = aligned == InterceptMessage.GroupCount && p.links.Length == 4;
        Line(new Rect(r.x,r.y,r.width*.53f,26), "LastAutumn_LiveReading".Translate(aligned,readable),
            ready ? TextSuccessColor : TextNormalColor);
        Line(new Rect(r.x+r.width*.53f,r.y,r.width*.47f,26),
            T(ready ? "ReadyToFile" : p.links.Length > 4 ? "ExtraLead" : "CalibrationLegend"),
            ready ? TextSuccessColor : TextWarningColor, TextAnchor.MiddleRight);
    }

    private void DrawRotors(Rect r,InterceptMessage p)
    {
        DrawCalibration(new Rect(r.x, r.y, r.width, 161), p);
        float y=r.y+167;
        float half=(r.width-10)/2;
        float b=r.x+half+10;
        Widgets.DrawBoxSolidWithOutline(new Rect(r.x,y,half,236),DeepBoxBgColor,SubBorderColor);
        Line(new Rect(r.x+6,y,half-164,46),T("StepA"),ActiveBlueColor);
        if(!p.screened && Widgets.ButtonText(new Rect(r.x+half-156,y+6,151,32),"LastAutumn_Sweep".Translate(LastAutumnRebelIntel.SweepCost)))
        {
            feedbackIsError = !IntelTracker.RequestSweep(p);
            feedbackText = T(feedbackIsError ? "NoIntel" : "Swept");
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
                    feedbackText = null;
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
                GUI.color=p.wheels[0]*100+p.wheels[1]*10+p.wheels[2]==n?ActiveBlueColor:Color.white;
                if(Widgets.ButtonText(new Rect(r.x+10+i*(half-16)/3,y+193,(half-22)/3,30),string.Join(" - ",digits)))
                {
                    feedbackText = null;
                    p.wheels=new List<int>(digits);
                }
                GUI.color=Color.white;
            }
        Widgets.DrawBoxSolidWithOutline(new Rect(b,y,half,236),DeepBoxBgColor,SubBorderColor);
        Line(new Rect(b+6,y,half-124,46),T("StepB"),TextWarningColor);
        if(Widgets.ButtonText(new Rect(b+half-112,y+6,106,32),T("ClearWires"))) {p.links="";p.socket=-1;feedbackText=null;}
        Line(new Rect(b+6,y+46,half-12,44),T("PlugHelp"),TextMutedColor);
        for(int i=0;i<10;i++)
        {
            int index=p.links.IndexOf((char)('0'+i));
            GUI.color=p.socket==i?TextWarningColor:index<0?Color.white:index<4?LeadColor(index/2):TextRedColor;
            if(Widgets.ButtonText(new Rect(b+10+(i%5)*(half-16)/5,y+94+(i/5)*37,(half-36)/5,32),i.ToString()))
            {
                feedbackText = null;
                if(index>=0) {p.links=p.links.Remove(index/2*2,2);p.socket=-1;}
                else if(p.socket==i) p.socket=-1;
                else if(p.socket<0 && p.links.Length<4) p.socket=i;
                else if(p.socket>=0) {p.links+=p.socket.ToString()+i;p.socket=-1;}
                SoundDefOf.Click.PlayOneShotOnCamera();
            }
            GUI.color=Color.white;
        }
        Widgets.DrawBoxSolidWithOutline(new Rect(b+5,y+174,half-10,56),PanelBgColor,SubBorderColor);
        Line(new Rect(b+9,y+176,half-123,50),p.links==""?T("NoWires"):Pairs(p.links),TextWarningColor);
        bool ready = p.RotorsMatch();
        GUI.color = ready ? TextSuccessColor : Color.white;
        if(Widgets.ButtonText(new Rect(r.xMax-110,y+185,100,34),T("Submit5"))) Finish(p,ready);
        GUI.color = Color.white;
    }

    private void DrawTwin(Rect r, InterceptMessage p)
    {
        float w = (r.width-60) / 5;
        for (int row = 0; row < 2; row++)
        {
            float y = r.y + row * 119;
            Color color = row == 0 ? ActiveBlueColor : TextWarningColor;
            Line(new Rect(r.x, y, 30, 105), (row == 0 ? "A" : "B") + "\n" + p.seams[row*6], color, TextAnchor.MiddleCenter);
            Line(new Rect(r.xMax-30, y, 30, 105), p.seams[row*6+5].ToString(), color, TextAnchor.MiddleCenter);
            for (int col = 0; col < 5; col++)
            {
                int slot = row * 5 + col, tile = p.strips[slot], offset = row * 6 + tile;
                Rect box = new Rect(r.x+30+col*w, y, w-4, 108);
                Widgets.DrawBoxSolidWithOutline(box, slot == p.focus ? BlueBgTint : DeepBoxBgColor,
                    slot == p.focus ? TextSuccessColor : SubBorderColor, 2);
                void Stamp(float dy, string label, Color ink) =>
                    Line(new Rect(box.x, box.y+dy, box.width, 28),label,ink,TextAnchor.MiddleCenter);
                Stamp(row == 0 ? 6 : 74, row == 0 ? p.CipherGroups[tile] : p.tape[tile], TextMutedColor);
                Text.Font = GameFont.Small;
                Stamp(39, $"{p.seams[offset]}   —   {p.seams[offset+1]}",color);
                Stamp(row == 0 ? 74 : 6, $"[ {p.seams[12+tile]} ]",TextNormalColor);
                Text.Font = GameFont.Tiny;
                Widgets.DrawHighlightIfMouseover(box);
                if (Widgets.ButtonInvisible(box))
                {
                    if (p.focus >= 0 && p.focus/5 == row)
                    {
                        int old = p.strips[p.focus];
                        p.strips[p.focus] = tile;
                        p.strips[slot] = old;
                        p.focus = -1;
                    }
                    else p.focus = slot;
                    feedbackText = null;
                }
            }
        }
        Line(new Rect(r.x,r.y+234,r.width,48),T("TwinHelp"),TextMutedColor);
        if (Widgets.ButtonText(new Rect(r.xMax-200,r.y+285,200,36),T("Submit7"))) Finish(p,p.StripsMatch());
    }
}
