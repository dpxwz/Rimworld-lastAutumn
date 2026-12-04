using System;
using LastAutumn;
using static LastAutumn.WhiteoutFinaleStage;

const int deadline = 100;
int cases = 0;
void Check(string name, WhiteoutFinaleStage expected, WhiteoutFinaleStage stage,
           int now = deadline, bool site = true, bool colonists = true, bool other = false,
           bool storm = false)
{
    var result = WhiteoutFinaleTimeline.Next(stage, now, deadline, site, colonists, other, storm);
    if (result != expected)
        throw new Exception($"{name}: expected {expected}, got {result}");
    cases++;
}

Check("old Chapter 5 save schedules once", Preparing, NotScheduled);
Check("unoccupied site does not schedule", NotScheduled, NotScheduled, colonists: false);
Check("preparation survives reload with same deadline", Preparing, Preparing, now: deadline - 1);
Check("no storm while the construction site is unoccupied", Preparing, Preparing, colonists: false);
Check("underground or unavailable site cannot start the storm", Preparing, Preparing, site: false);
Check("an existing whiteout does not stack", Preparing, Preparing, other: true);
Check("storm starts at the first eligible deadline", Active, Preparing);
Check("does not finish early if the condition is absent", Active, Active, now: deadline - 1);
Check("waits for the condition manager to finish the storm", Active, Active, storm: true);
Check("an occupied site survives the storm", Survived, Active);
Check("an abandoned site does not get a victory", SiteLost, Active, site: false);
Check("a caravan cannot claim the site survived", SiteLost, Active, colonists: false);
Check("completed state is stable after reload", Survived, Survived);
Check("lost state is not restarted when someone returns", SiteLost, SiteLost);
Console.WriteLine($"Passed {cases} finale timeline cases.");
