using LudeonTK;
using RimWorld;
using Verse;

namespace Helodrace.Foundation.Suspects
{
    // Developer output only; not player-facing text.
    public static class SuspectDebugActions
    {
        private const string Category = "Helodrace Suspects";

        [DebugAction(Category, "Designate suspect", actionType = DebugActionType.ToolMapForPawns, allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void Designate(Pawn pawn)
        {
            if (!SuspectRegistry.Designate(pawn)) Log.Message("[Helodrace.Suspects] " + pawn.LabelShort + " cannot be a suspect.");
            else Log.Message("[Helodrace.Suspects] " + pawn.LabelShort + " resistance " + SuspectRegistry.ResistanceOf(pawn).ToString("0.00"));
        }

        [DebugAction(Category, "Clear suspect", actionType = DebugActionType.ToolMapForPawns, allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void Clear(Pawn pawn) => SuspectRegistry.Clear(pawn);

        [DebugAction(Category, "Resistance 0", actionType = DebugActionType.ToolMapForPawns, allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void NoResistance(Pawn pawn) => SuspectRegistry.Designate(pawn, 0f);

        [DebugAction(Category, "Resistance 1", actionType = DebugActionType.ToolMapForPawns, allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void FullResistance(Pawn pawn) => SuspectRegistry.Designate(pawn, 1f);

        [DebugAction(Category, "Log assessment (nearest colonist)", actionType = DebugActionType.ToolMapForPawns, allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void LogAssessment(Pawn pawn)
        {
            Pawn commander = null;
            foreach (Pawn colonist in pawn.Map.mapPawns.FreeColonistsSpawned)
                if (commander == null || colonist.Position.DistanceToSquared(pawn.Position) < commander.Position.DistanceToSquared(pawn.Position))
                    commander = colonist;
            SuspectAssessment a = SuspectRegistry.Assess(pawn, commander, SuspectRegistry.IsArmed(commander));
            if (a == null) { Log.Message("[Helodrace.Suspects] " + pawn.LabelShort + " is not a suspect."); return; }
            Log.Message("[Helodrace.Suspects] " + pawn.LabelShort + " facing " + (commander?.LabelShort ?? "nobody")
                + ": state " + SuspectRegistry.StateOf(pawn) + ", pressure " + SuspectRegistry.PressureOn(pawn).ToString("0.00")
                + ", resistance " + SuspectRegistry.ResistanceOf(pawn).ToString("0.00") + ", feigning " + SuspectRegistry.IsFeigning(pawn)
                + ", aggression " + a.Aggression.ToString("0.00") + ", flight " + a.Flight.ToString("0.00")
                + "\n" + SuspectReader.Explain(a));
        }
    }
}
