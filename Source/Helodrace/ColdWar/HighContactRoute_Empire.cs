using RimWorld;
using Verse;

namespace Helodrace
{
    /// <summary>
    /// Empire route (Docs/HighFaction_Contact.md, "제국 루트"). Common line: steps 1-5, needs Royalty and an alliance with
    /// the Empire; without Royalty the route does not exist there. Short line: starts at step 3 at once, no Royalty needed.
    /// The steps themselves are not built yet; the route holds at its entry step.
    /// </summary>
    public class HighContactRoute_Empire : HighContactRoute
    {
        public override bool ExistsOn(HighContactLine line) => HighContactLineUtility.IsShortLine(line) || ModsConfig.RoyaltyActive;

        public override bool CommonEntryMet()
        {
            Faction empire = GameComponent_HighContact.EmpireFaction;
            return empire != null && !empire.defeated && empire.RelationKindWith(Faction.OfPlayer) == FactionRelationKind.Ally;
        }

        public override TaggedString CommonEntryText() => "HD_HighContactRoute_Empire_Entry".Translate();

        public override string EntryStep(HighContactLine line) => HighContactLineUtility.IsShortLine(line) ? "3" : "1";
    }
}
