using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Helodrace.Foundation.Suspects
{
    /// <summary>Right-click a suspect: order them to give up, or read how they are taking it.</summary>
    public sealed class FloatMenuOptionProvider_Suspect : FloatMenuOptionProvider
    {
        protected override bool Drafted => true;
        protected override bool Undrafted => true;
        protected override bool Multiselect => true;

        public override IEnumerable<FloatMenuOption> GetOptionsFor(Pawn clickedPawn, FloatMenuContext context)
        {
            SuspectState state = SuspectRegistry.StateOf(clickedPawn);
            if (state is SuspectState.None or SuspectState.Restrained || clickedPawn.Downed) yield break;
            var commanders = new List<Pawn>();
            bool armed = false;
            foreach (Pawn pawn in context.ValidSelectedPawns)
                if (SuspectRegistry.CanCommand(pawn, clickedPawn))
                {
                    commanders.Add(pawn);
                    armed |= SuspectRegistry.IsArmed(pawn);
                }
            if (commanders.Count == 0) yield break;
            string name = clickedPawn.LabelShort;
            if (armed) yield return Order("HD_Suspect_OrderAimed", commanders, clickedPawn, true);
            yield return Order("HD_Suspect_OrderLowered", commanders, clickedPawn, false);
            Pawn first = commanders[0];
            yield return new FloatMenuOption("HD_Suspect_Assess".Translate(name), () => ShowAssessment(clickedPawn, first));
        }

        private static FloatMenuOption Order(string key, List<Pawn> commanders, Pawn suspect, bool aim) =>
            new FloatMenuOption(key.Translate(suspect.LabelShort), () =>
            {
                foreach (Pawn commander in commanders) SuspectRegistry.OrderSurrender(commander, suspect, aim, playerOrder: true);
            }, MenuOptionPriority.High, null, suspect);

        public static void ShowAssessment(Pawn suspect, Pawn commander)
        {
            bool aim = SuspectRegistry.IsArmed(commander);
            SuspectAssessment assessment = SuspectRegistry.Assess(suspect, commander, aim);
            if (assessment == null) return;
            string text = "HD_Suspect_AssessHeader".Translate(suspect.LabelShortCap, commander.LabelShortCap,
                    GameComponent_Suspects.StateLabel(SuspectRegistry.StateOf(suspect)), SuspectRegistry.PressureOn(suspect).ToStringPercent())
                + "\n\n" + SuspectReader.Explain(assessment);
            Find.WindowStack.Add(new Dialog_MessageBox(text));
        }
    }
}
