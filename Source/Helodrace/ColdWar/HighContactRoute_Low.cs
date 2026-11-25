using RimWorld;
using Verse;

namespace Helodrace
{
    /// <summary>
    /// LOW route through the Mercantile Association (Docs/HighFaction_Contact.md, "LOW 루트"). Common line: steps 1-5,
    /// opened at goodwill 50 or more with the Association. Short line: 1C, 2C, 3C, open at once.
    /// The steps themselves are not built yet; the route holds at its entry step.
    /// </summary>
    public class HighContactRoute_Low : HighContactRoute
    {
        public const int CommonEntryGoodwill = 50;

        public override bool CommonEntryMet()
        {
            Faction low = GameComponent_HighContact.LowFaction;
            return low != null && low.PlayerGoodwill >= CommonEntryGoodwill;
        }

        public override TaggedString CommonEntryText() =>
            "HD_HighContactRoute_Low_Entry".Translate(GameComponent_HighContact.LowFaction?.Name ?? "?", CommonEntryGoodwill);

        public override string EntryStep(HighContactLine line) => HighContactLineUtility.IsShortLine(line) ? "1C" : "1";
    }
}
