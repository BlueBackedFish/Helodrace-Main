using System;
using System.Collections.Generic;
using System.Text;
using Helodrace.RaidAI;
using RimWorld;
using Verse;

namespace Helodrace.Foundation.Suspects
{
    /// <summary>Turns two pawns on a map into <see cref="SuspectReadings"/>, and an assessment into text.</summary>
    public static class SuspectReader
    {
        private const string FlashbangDefName = "HD_FlashbangSuppression";

        public static SuspectReadings Read(Pawn suspect, Pawn commander, bool aimed, bool voiced, float resistance, bool committed)
        {
            SuspectComplianceDef def = SuspectComplianceDef.Current;
            var r = new SuspectReadings
            {
                Resistance = resistance,
                Fortitude = SuspectCompliance.FortitudeOf(suspect.GetStatValue(StatDefOf.MentalBreakThreshold), def.ordinaryBreakThreshold),
                PsychicSensitivity = suspect.GetStatValue(StatDefOf.PsychicSensitivity) - 1f,
                Suppression = SuppressionOf(suspect),
                Pain = suspect.health.hediffSet.PainTotal,
                Injury = 1f - suspect.health.summaryHealth.SummaryHealthPercent,
                Armed = SuspectRegistry.IsArmed(suspect),
                CanFight = CanFight(suspect),
                CanFlee = CanFlee(suspect),
                Committed = committed
            };
            ReadTraits(suspect, def, ref r);
            ReadDrugs(suspect, def, ref r);
            r.Outnumbered = OutnumberedOf(suspect, def.forceRange);
            if (commander == null || !commander.Spawned || commander.Map != suspect.Map) return r;

            float distance = commander.Position.DistanceTo(suspect.Position);
            bool sight = GenSight.LineOfSight(suspect.Position, commander.Position, suspect.Map);
            float light = def.darknessVisibility + (1f - def.darknessVisibility)
                * SuspectCompliance.Clamp01(suspect.Map.glowGrid.GroundGlowAt(commander.Position) * 2f);
            r.Visibility = sight ? light * SuspectCompliance.Clamp01(suspect.health.capacities.GetLevel(PawnCapacityDefOf.Sight)) : 0f;
            r.Audibility = SuspectCompliance.Clamp01(suspect.health.capacities.GetLevel(PawnCapacityDefOf.Hearing));
            r.Proximity = SuspectCompliance.ProximityOf(distance, def.closeRange, def.commandRange);
            r.Voice = voiced ? VoiceOf(commander) : 0f;
            r.CommanderArmed = SuspectRegistry.IsArmed(commander);
            r.WeaponAimed = aimed;
            AttireReading attire = AttireOf(commander, def);
            r.Uniform = attire.Uniform;
            r.BodyArmor = attire.BodyArmor;
            r.Helmet = attire.Helmet;
            r.FaceCover = attire.FaceCover;
            return r;
        }

        public static bool CanFight(Pawn pawn) => !pawn.WorkTagIsDisabled(WorkTags.Violent)
            && pawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation);

        public static bool CanFlee(Pawn pawn) => pawn.health.capacities.CapableOf(PawnCapacityDefOf.Moving) && pawn.CanReachMapEdge();

        /// <summary>Gunfire suppression and flashbang effects do not add up: the stronger one rules.</summary>
        public static float SuppressionOf(Pawn pawn)
        {
            float level = SuppressionService.Level(pawn);
            List<Hediff> hediffs = pawn.health.hediffSet.hediffs;
            for (int i = 0; i < hediffs.Count; i++)
                if (hediffs[i].def.defName == FlashbangDefName) level = MathF.Max(level, hediffs[i].Severity);
            return SuspectCompliance.Clamp01(level);
        }

        private static float VoiceOf(Pawn commander)
        {
            SkillRecord social = commander.skills?.GetSkill(SkillDefOf.Social);
            if (social == null || social.TotallyDisabled) return 0f;
            return (0.25f + 0.75f * social.Level / 20f)
                * SuspectCompliance.Clamp01(commander.health.capacities.GetLevel(PawnCapacityDefOf.Talking));
        }

        private static void ReadTraits(Pawn suspect, SuspectComplianceDef def, ref SuspectReadings r)
        {
            List<Trait> traits = suspect.story?.traits?.allTraits;
            if (traits == null) return;
            foreach (Trait trait in traits)
                if (!trait.Suppressed)
                    foreach (SuspectTraitEffect effect in def.traits)
                        if (effect.trait == trait.def.defName && effect.degree == trait.Degree)
                        {
                            r.TraitWill += effect.will;
                            r.TraitAggression += effect.aggression;
                        }
        }

        private static void ReadDrugs(Pawn suspect, SuspectComplianceDef def, ref SuspectReadings r)
        {
            foreach (Hediff hediff in suspect.health.hediffSet.hediffs)
            {
                if (hediff is Hediff_Addiction)
                {
                    // Stage 1 of an addiction is withdrawal.
                    if (hediff.CurStageIndex >= 1) r.Withdrawal = 1f;
                    continue;
                }
                foreach (SuspectDrugEffect drug in def.drugs)
                {
                    if (drug.hediff != hediff.def.defName) continue;
                    float severity = SuspectCompliance.Clamp01(hediff.Severity);
                    r.Stimulants += drug.stimulant * severity;
                    r.Sedatives += drug.sedative * severity;
                    r.Intoxication += drug.intoxication * severity;
                }
            }
        }

        /// <summary>Opponents the suspect can be reached by, against people standing on the suspect's side.</summary>
        private static float OutnumberedOf(Pawn suspect, float range)
        {
            int opponents = 0, side = 1;
            foreach (Pawn pawn in suspect.Map.mapPawns.AllPawnsSpawned)
            {
                if (pawn == suspect || !pawn.RaceProps.Humanlike || pawn.Dead || pawn.Downed
                    || !pawn.Position.InHorDistOf(suspect.Position, range)) continue;
                if (IsOpponent(pawn, suspect)) { if (SuspectRegistry.IsArmed(pawn)) opponents++; }
                else if (pawn.Faction != null && pawn.Faction == suspect.Faction && !SuspectRegistry.HasSurrendered(pawn)) side++;
            }
            return SuspectCompliance.Outnumbered(opponents, side);
        }

        /// <summary>The colony is always the other side, even when the suspect's faction is neutral.</summary>
        public static bool IsOpponent(Pawn pawn, Pawn suspect) => pawn != suspect && !pawn.IsPrisoner
            && !SuspectRegistry.IsSuspect(pawn) && (pawn.Faction == Faction.OfPlayer || pawn.HostileTo(suspect));

        public static AttireReading AttireOf(Pawn commander, SuspectComplianceDef def)
        {
            var pieces = new List<AttirePiece>();
            if (commander.apparel != null)
                foreach (Apparel apparel in commander.apparel.WornApparel) pieces.Add(PieceOf(apparel, def));
            return SuspectAttire.Read(pieces, def.attire);
        }

        private static AttirePiece PieceOf(Apparel apparel, SuspectComplianceDef def)
        {
            ApparelProperties props = apparel.def.apparel;
            var piece = new AttirePiece
            {
                SharpArmor = apparel.GetStatValue(StatDefOf.ArmorRating_Sharp),
                Condition = apparel.def.useHitPoints && apparel.MaxHitPoints > 0 ? apparel.HitPoints / (float)apparel.MaxHitPoints : 1f
            };
            foreach (BodyPartGroupDef group in props.bodyPartGroups)
                switch (group.defName)
                {
                    case "Torso": piece.Torso = true; break;
                    case "Legs": piece.Legs = true; break;
                    case "UpperHead": piece.Head = true; break;
                    case "FullHead": piece.Head = piece.Eyes = piece.Mouth = true; break;
                    case "Eyes": piece.Eyes = true; break;
                    case "Teeth": case "Mouth": piece.Mouth = true; break;
                }
            foreach (string tag in props.tags)
            {
                foreach (SuspectUniformTag uniform in def.uniformTags)
                    if (uniform.tag == tag) piece.Uniform = MathF.Max(piece.Uniform, uniform.authority);
                if (def.protectiveTags.Contains(tag)) piece.Protective = true;
            }
            return piece;
        }

        /// <summary>The breakdown shown to the player, strongest influence first.</summary>
        public static string Explain(SuspectAssessment assessment)
        {
            var rows = new List<(string label, float value)> { ("HD_Suspect_Factor_Base".Translate(), assessment.Base) };
            foreach (SuspectFactor factor in Enum.GetValues<SuspectFactor>())
                if (MathF.Abs(assessment[factor]) >= 0.005f) rows.Add((("HD_Suspect_Factor_" + factor).Translate(), assessment[factor]));
            rows.Sort((x, y) => MathF.Abs(y.value).CompareTo(MathF.Abs(x.value)));
            var text = new StringBuilder();
            foreach ((string label, float value) in rows) text.AppendLine("  " + label + ": " + Points(value));
            text.AppendLine("HD_Suspect_Total".Translate(Points(assessment.Score)));
            text.Append("HD_Suspect_Settles".Translate(assessment.TargetPressure.ToStringPercent()));
            return text.ToString();
        }

        private static string Points(float value) => (value * 100f).ToString("+0;-0;0");
    }
}
