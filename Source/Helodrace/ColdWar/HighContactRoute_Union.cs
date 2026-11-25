using RimWorld;
using Verse;

namespace Helodrace
{
    /// <summary>
    /// Outlander union route (Docs/HighFaction_Contact.md, "외지인 연합 루트"). Common line: steps 1-5, needs an alliance
    /// with a vanilla OutlanderCivil faction. Short line: 2C (Investor), then 4 and 5, open at once.
    /// The steps themselves are not built yet; the route holds at its entry step.
    /// </summary>
    public class HighContactRoute_Union : HighContactRoute
    {
        public override bool CommonEntryMet() => GameComponent_HighContact.UnionAlly() != null;

        public override TaggedString CommonEntryText() => "HD_HighContactRoute_Union_Entry".Translate();

        public override string EntryStep(HighContactLine line) => HighContactLineUtility.IsShortLine(line) ? "2C" : "1";
    }
}
