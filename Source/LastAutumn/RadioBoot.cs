using UnityEngine;
using Verse;

namespace LastAutumn;

internal sealed class RadioBoot
{
    private static readonly string[] Mouse =
    {
        "                              .:==++++==:.",
        "                           .+##############+.",
        "                         .####*-.      .-*####.",
        "                        :###=   .:====:.   =###:",
        "                        ###:  =##########=  :###",
        "                       :###  ##############  ###:",
        "                       .###: ############## :###.",
        "                 .:--=+####+  *##########*  +##+",
        "             .+##############:  -+####+-  :##+.",
        "          .+###################=.        .-:",
        "        .#########*=-==*###########++==:",
        "      .#########=        +##############+.",
        "     +#########    .:.    ################+",
        "   .##########    #####   #################:",
        "  :###########    #####   ##################",
        "  ############+    .:.   +##################:",
        "   #############=.     :####################+",
        ".+#################***######################+",
        "  -+########################################:",
        "      =####################################+",
        "        :+###############################*-",
        "            .:-=++++=-:.  .:-=+******+=:.",
    };

    private static readonly string[] Checks =
    {
        "Power supply", "Battery voltage", "Filament continuity", "Receiver valves",
        "Audio amplifier", "Frequency reference", "Tuning circuit", "Antenna relay",
        "Local oscillator", "Signal meter", "Transmitter valves", "Line voltage",
        "Call sign register", "Channel selector", "Station directory", "Carrier detect", "Receiver ready"
    };

    private static readonly Color Ok = new Color(0.44f, 0.85f, 0.47f);
    private readonly Color ink;
    private readonly string[] output;
    private readonly string[] details;
    private readonly float start = Time.realtimeSinceStartup;
    private GUIStyle style;

    internal static RadioBoot Begin(bool rebel)
    {
        var campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
        return campaign != null && campaign.TryBeginRadioBoot(rebel) ? new RadioBoot(rebel) : null;
    }

    private RadioBoot(bool rebel)
    {
        ink = rebel ? new Color(0.94f, 0.46f, 0.40f) : new Color(0.87f, 0.77f, 0.40f);
        output = (string[])Checks.Clone();
        if (rebel)
        {
            output[12] = "Local call sign";
            output[14] = "External cipher unit";
        }

        string id = rebel ? "--------" : "RAE-0714";
        string prefix = rebel ? "LastAutumn_RebelBoot" : "LastAutumn_KingdomBoot";
        details = new string[]
        {
            (rebel ? "FIELD TRANSCEIVER" : "ROYAL ENGINEERING") + "    /    S/N " + id,
            (prefix + "Name").Translate().ToString(),
            "--------------------------------------",
            (prefix + "Network").Translate().ToString(),
            "ID  " + id + "          CH  " + (rebel ? "07" : "01"),
            "[ RX ]  " + (prefix + "Connected").Translate().ToString()
        };
    }

    internal bool Draw(Rect rect)
    {
        float ms = (Time.realtimeSinceStartup - start) * 1000f;
        var ev = Event.current;
        if (ev.type == EventType.MouseDown && ev.button == 0 && rect.Contains(ev.mousePosition))
        {
            ev.Use();
            return false;
        }
        if (ms >= 5100f)
            return false;
        if (ev.type != EventType.Repaint)
            return true;

        style ??= new GUIStyle(Text.fontStyles[(int)GameFont.Small])
        {
            wordWrap = false, richText = false, alignment = TextAnchor.MiddleCenter,
            clipping = TextClipping.Overflow
        };
        style.normal.textColor = Color.white;
        Color previous = GUI.color;
        try
        {
            GUI.color = Color.white;
            Widgets.DrawBoxSolid(rect, Color.black);
            float scale = Mathf.Min(rect.width / 840f, rect.height / 560f);
            if (ms < 1900f)
                DrawChecks(rect.center, scale, ms);
            else if (ms >= 2250f)
                DrawEmblem(rect.center, scale, ms);
        }
        finally
        {
            GUI.color = previous;
        }
        return true;
    }

    private void DrawChecks(Vector2 center, float scale, float ms)
    {
        style.fontSize = Mathf.RoundToInt(15f * scale);
        style.alignment = TextAnchor.MiddleLeft;
        void Line(int row, string text, Color color, float offset = 0f)
        {
            GUI.color = color;
            GUI.Label(new Rect(center.x + (offset - 350f) * scale,
                center.y + (row - 11.5f) * 22f * scale, (700f - offset) * scale, 22f * scale), text, style);
        }

        Line(0, details[0], Color.white);
        Line(2, "Power-on self test", Color.white);
        for (int i = 0; i < output.Length; i++)
        {
            float at = 130 + i * 66 + (i > 3 ? 150 : 0) + (i > 8 ? 160 : 0);
            if (ms < at)
                break;
            Line(i + 4, output[i], Color.white, 20f);
            Line(i + 4, "........................................................", Color.gray, 225f);
            bool done = ms - at >= (i == 3 || i == 8 ? 185 : 50);
            Line(i + 4, done ? "[ OK ]" : "_", done ? Ok : Color.white, 630f);
        }
        if (ms >= 1600f)
            Line(22, "Self test complete.", Color.white);
    }

    private void DrawEmblem(Vector2 center, float scale, float ms)
    {
        style.alignment = TextAnchor.MiddleCenter;
        style.fontSize = Mathf.RoundToInt(15f * scale);
        GUI.color = ink;
        // Fixed cells preserve the ASCII silhouette even with proportional game fonts.
        for (int y = 0; y < Mouse.Length && ms >= 2250 + 34 * y; y++)
        {
            string row = Mouse[y];
            for (int x = 0; x < row.Length; x++)
            {
                if (row[x] == ' ')
                    continue;
                GUI.Label(new Rect(center.x + ((x - 24) * 9f - 10f) * scale,
                    center.y + (y * 15f - 252f) * scale, 20f * scale, 20f * scale),
                    row[x] switch { '#' => "#", '.' => ".", ':' => ":", '+' => "+",
                        '-' => "-", '*' => "*", _ => "=" }, style);
            }
        }

        void Line(int index, float y, Color color)
        {
            GUI.color = color;
            GUI.Label(new Rect(center.x - 360f * scale, center.y + y * scale,
                720f * scale, 28f * scale), details[index], style);
        }

        style.fontSize = Mathf.RoundToInt(20f * scale);
        if (ms >= 3000f) Line(1, 105f, ink);
        style.fontSize = Mathf.RoundToInt(15f * scale);
        if (ms >= 3080f) Line(2, 129f, Color.gray);
        if (ms >= 3170f) Line(3, 153f, Color.white);
        if (ms >= 3260f) Line(4, 177f, Color.white);
        if (ms >= 3980f) Line(5, 225f, Ok);
    }
}
