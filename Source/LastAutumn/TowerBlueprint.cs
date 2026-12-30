using System;
using System.Collections.Generic;
using Verse;

namespace LastAutumn;

// The stable keys are shared by the save data and the two language files.
internal static class TowerBlueprint
{
    internal enum Stat { Output, Coal, Radiation, Wear, Research }

    internal sealed class Module
    {
        internal readonly string Key;
        internal readonly (Stat Stat, int Amount)[] Changes;
        internal readonly bool HasRule;

        internal Module(string key, params (Stat, int)[] changes)
            : this(key, changes.Length == 0, changes) { }

        internal Module(string key, bool hasRule, params (Stat, int)[] changes)
        {
            Key = key;
            Changes = changes;
            HasRule = hasRule;
        }

        internal string Description()
        {
            var parts = new List<string>();
            foreach (var (stat, amount) in Changes)
                parts.Add(Label(stat.ToString()) + " " + Percent(amount));
            if (HasRule)
                parts.Add(Label(Key + "Rule"));
            return string.Join("  /  ", parts);
        }
    }

    internal sealed class Slot
    {
        internal readonly string Key;
        internal readonly int Chapter;
        internal readonly Module[] Options;
        internal int Tier => Key switch { "Boiler" => 1, "Core" => 2, _ => 0 };
        internal int Cost => Tier switch { 1 => 100, 2 => 250, _ => 0 };
        internal Slot(string key, int chapter, params Module[] options)
        {
            Key = key;
            Chapter = chapter;
            Options = options;
        }

        internal Module Find(string key) => Array.Find(Options, m => m.Key == key);
    }

    internal static readonly Slot[] Slots =
    {
        new("Boiler", 3,
            new("Efficient", (Stat.Coal, -20)),
            new("Pressure", (Stat.Output, 30), (Stat.Coal, 15)),
            new("Mixed"), new("Slow"), new("Pulverized")),
        new("Core", 4,
            new("Reinforced", (Stat.Wear, -35)),
            new("Dual", (Stat.Output, 30), (Stat.Wear, 50)),
            new("Thermoelectric"),
            new("Regulator"), new("Diagnostics", (Stat.Research, 25))),
        new("Radiator", 5,
            new("Pump", (Stat.Radiation, 35)),
            new("Ring"), new("Flush"), new("Priority"), new("Recovery")),
        new("Control", 5,
            new("AutoRepair"), new("Emergency"),
            new("Suppressor", true, (Stat.Output, -15)),
            new("Defence"), new("Dawn"))
    };

    internal static string Label(string key) => ("LA_Plan_" + key).Translate();
    internal static string Percent(int amount) => amount.ToString("+0;-0;0") + "%";

    internal sealed class Summary
    {
        internal readonly Dictionary<Stat, int> Totals = new();
        internal readonly List<Module> Rules = new();
        internal int Count;

        internal Summary(string[] plan, int chapter)
        {
            for (int i = 0; i < Slots.Length; i++)
            {
                var slot = Slots[i];
                if (chapter < slot.Chapter || slot.Find(plan[i]) is not Module module)
                    continue;
                Count++;
                foreach (var (stat, amount) in module.Changes)
                {
                    Totals.TryGetValue(stat, out int total);
                    Totals[stat] = total + amount;
                }
                if (module.HasRule)
                    Rules.Add(module);
            }
        }
    }
}
