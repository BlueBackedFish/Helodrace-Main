using LudeonTK;
using Verse;

namespace Helodrace.Foundation.ControlRound
{
    public static class ControlRoundDebug
    {
        private static HediffDef Def => DefDatabase<HediffDef>.GetNamed("HD_ControlRoundEmbedded");

        [DebugAction("Helodrace", "ACM control round: embed", actionType = DebugActionType.ToolMapForPawns, allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void Embed(Pawn pawn) => ControlRounds.TryEmbed(pawn, Def, pawn.RaceProps.body.corePart);

        [DebugAction("Helodrace", "ACM control round: remove", actionType = DebugActionType.ToolMapForPawns, allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void Remove(Pawn pawn) => ControlRounds.Remove(pawn);

        [DebugAction("Helodrace", "ACM control round: log state", actionType = DebugActionType.ToolMapForPawns, allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void LogState(Pawn pawn) => Log.Message($"[Helodrace] {pawn}: round={ControlRounds.EmbeddedIn(pawn) != null}, "
            + $"controlled={ControlRounds.IsControlled(pawn)}, playerControlled={pawn.IsColonistPlayerControlled}, drafted={pawn.Drafted}, "
            + $"anchor={ControlRounds.EmbeddedIn(pawn)?.Anchor}, job={pawn.CurJob}, giver={pawn.CurJob?.jobGiver?.GetType().Name}, target={pawn.mindState?.enemyTarget}");
    }
}
