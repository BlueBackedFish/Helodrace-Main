using HarmonyLib;
using Verse;
using RimWorld;
using System.Reflection;
using System.Collections.Generic;
using System.Linq;

namespace Helodrace
{
    [StaticConstructorOnStartup]
    public static class HelodraceMod
    {
        static HelodraceMod()
        {
            var harmony = new Harmony("YourName.Helodrace");
            TacticalEngineSelection.InstallPatches(harmony, Assembly.GetExecutingAssembly());
            DoorBreachFaultUtility.InitializeDoorDefs();
            HelodRace.Initialize();
            HelodGeneDrugLinks.Apply();
            
            RemoveQualityFromHelodraceGuns();
            PersonalReload.InjectComps();
            Economy.HelodMoneyTrading.AddMoneyStockToTraderKinds();
            MethodWarmup.Start();
        }

        private static void RemoveQualityFromHelodraceGuns()
        {
            int count = 0;
            foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                if (!IsHelodraceGun(def) || def.comps == null)
                {
                    continue;
                }

                int removed = def.comps.RemoveAll(comp => comp?.compClass == typeof(CompQuality));
                if (removed > 0)
                {
                    count++;
                }
            }

            Log.Message($"Helodrace initialized. Removed quality comp from {count} Helodrace guns.");
        }

        private static bool IsHelodraceGun(ThingDef def)
        {
            return def?.defName != null
                && def.defName.StartsWith("HD_Gun_")
                && def.IsRangedWeapon;
        }
    }

    public class HelodraceBase : Mod
    {
        public static HelodraceBase Instance { get; private set; }
        public RaidSettings RaidOptions { get; }

        public HelodraceBase(ModContentPack content) : base(content)
        {
            Instance = this;
            RaidOptions = GetSettings<RaidSettings>();
            Log.Message("Helodrace Mod loaded.");
        }
        public override string SettingsCategory() => "Helodrace";
        public override void DoSettingsWindowContents(UnityEngine.Rect rect)
        {
            var listing = new Listing_Standard(); listing.Begin(rect);
            listing.CheckboxLabeled("HD_Settings_LimitToOnePlatoon".Translate(), ref RaidOptions.limitToOnePlatoon,
                "HD_Settings_LimitToOnePlatoon_Desc".Translate());
            listing.CheckboxLabeled("HD_Settings_TacticalAI".Translate(), ref RaidOptions.tacticalAI,
                "HD_Settings_TacticalAI_Desc".Translate());
            listing.CheckboxLabeled("HD_Settings_DoctrineRaidAI".Translate(), ref RaidOptions.doctrineRaidAI,
                "HD_Settings_DoctrineRaidAI_Desc".Translate());
            listing.CheckboxLabeled("HD_Settings_RaidSupportHe".Translate(), ref RaidOptions.raidSupportHeEnabled,
                "HD_Settings_RaidSupportHe_Desc".Translate());
            listing.CheckboxLabeled("HD_Settings_RaidDebugOverlay".Translate(), ref RaidOptions.raidDebugOverlay,
                "HD_Settings_RaidDebugOverlay_Desc".Translate());
            listing.CheckboxLabeled("HD_Settings_BodyVariants".Translate(), ref RaidOptions.bodyVariants,
                "HD_Settings_BodyVariants_Desc".Translate());
            listing.CheckboxLabeled("HD_Settings_AppendageAnimation".Translate(), ref RaidOptions.appendageAnimation,
                "HD_Settings_AppendageAnimation_Desc".Translate());
            listing.CheckboxLabeled("HD_Settings_BodyAnimation".Translate(), ref RaidOptions.bodyAnimation,
                "HD_Settings_BodyAnimation_Desc".Translate());
            listing.CheckboxLabeled("HD_Settings_AcmCrtEffect".Translate(), ref RaidOptions.acmCrtEffect,
                "HD_Settings_AcmCrtEffect_Desc".Translate());
            if (RaidSettings.UnifiedBallisticsLocked)
            {
                listing.Label("HD_Settings_UnifiedBallistics_Locked".Translate());
            }
            else
            {
                listing.CheckboxLabeled("HD_Settings_UnifiedBallistics".Translate(), ref RaidOptions.unifiedBallistics,
                    "HD_Settings_UnifiedBallistics_Desc".Translate());
            }
            listing.Gap();
            listing.Label("HD_Settings_Experimental".Translate());
            if (PersonalReload.ExternalAmmunitionOwner)
            {
                listing.Label("HD_Settings_PersonalReload_External".Translate());
            }
            else
            {
                listing.CheckboxLabeled("HD_Settings_PersonalReload".Translate(), ref RaidOptions.personalReload,
                    "HD_Settings_PersonalReload_Desc".Translate());
            }
            listing.Gap();
            listing.Label("HD_Ballistics_DebugSettings".Translate());
            listing.CheckboxLabeled("HD_Ballistics_DebugImpacts".Translate(), ref RaidOptions.ballisticImpactDebug,
                "HD_Ballistics_DebugImpacts_Desc".Translate());
            listing.CheckboxLabeled("HD_Ballistics_DebugSpall".Translate(), ref RaidOptions.ballisticSpallDebug,
                "HD_Ballistics_DebugSpall_Desc".Translate());
            listing.Label("HD_Ballistics_DebugDuration".Translate(RaidOptions.ballisticDebugSeconds.ToString("0")));
            RaidOptions.ballisticDebugSeconds = listing.Slider(RaidOptions.ballisticDebugSeconds, 1f, 20f);
            listing.End();
        }
        public override void WriteSettings()
        {
            base.WriteSettings();
            HelodBodyVariants.ApplyToLoadedPawns();
        }
    }

    [HarmonyPatch(typeof(LifeStageWorker_HumanlikeAdult), nameof(LifeStageWorker_HumanlikeAdult.Notify_LifeStageStarted))]
    public static class Fix_LifeStageNullRef
    {
        [HarmonyPrefix]
        public static bool Prefix(Pawn pawn, LifeStageDef previousLifeStage)
        {
            if (pawn == null || pawn.story == null)
            {
                return false; // Skip the original method and all postfixes if components are not yet fully generated (e.g., during early pawn component generation)
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(ExpectationsUtility), nameof(ExpectationsUtility.CurrentExpectationFor), new[] { typeof(Pawn) })]
    public static class Patch_CurrentExpectationFor
    {
        [HarmonyPostfix]
        public static void Postfix(Pawn p, ref ExpectationDef __result)
        {
            if (p?.genes != null)
            {
                // If the pawn has the Arrogant Leader gene, increase their expectations by 1 tier (Expectations +1)
                if (p.genes.HasActiveGene(DefDatabase<GeneDef>.GetNamed("HD_Gene_ArrogantLeader")))
                {
                    __result = GetHigherExpectation(__result);
                }
            }
        }

        private static ExpectationDef GetHigherExpectation(ExpectationDef current)
        {
            if (current == null) return current;

            List<ExpectationDef> allExpectations = DefDatabase<ExpectationDef>.AllDefsListForReading;
            if (allExpectations == null) return current;

            // Sort expectations by 'order'
            var sorted = allExpectations.OrderBy(e => e.order).ToList();
            int index = sorted.IndexOf(current);
            if (index >= 0 && index < sorted.Count - 1)
            {
                return sorted[index + 1]; // Return the next higher expectation level!
            }
            return current;
        }
    }
}
