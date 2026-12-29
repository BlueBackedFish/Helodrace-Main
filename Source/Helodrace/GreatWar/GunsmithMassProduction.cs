using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Helodrace
{
    internal static class GunsmithMassProduction
    {
        private const string GunSmithTableDefName = "HD_GunSmithTable";
        private const float BaseMassProductionBonus = 0.35f;
        private const float PerFacilityBonus = 0.15f;
        private const int MaxFacilityCount = 4;
        private const float PerStreakBonus = 0.10f;
        private const int MaxStreakCount = 4;

        private readonly struct StreakState
        {
            public readonly RecipeDef Recipe;
            public readonly int Streak;

            public StreakState(RecipeDef recipe, int streak)
            {
                Recipe = recipe;
                Streak = streak;
            }
        }

        private static readonly Dictionary<int, StreakState> Streaks = new Dictionary<int, StreakState>();

        public static void Clear() => Streaks.Clear();

        public static bool IsGunsmithTable(Thing thing) => thing is Building_WorkTable table && table.def?.defName == GunSmithTableDefName;

        public static bool IsRangedWeaponRecipe(RecipeDef recipe) => recipe?.ProducedThingDef?.IsRangedWeapon == true;

        public static int ActiveFacilityCount(Building_WorkTable table)
        {
            if (table == null || !table.Spawned) return 0;
            var affected = table.TryGetComp<CompAffectedByFacilities>();
            if (affected == null) return 0;
            int count = 0;
            foreach (Thing facility in affected.LinkedFacilitiesListForReading)
            {
                if (facility == null || !affected.IsFacilityActive(facility)) continue;
                if (LinkedFacilityRecipes.IsOperational(facility)) count++;
            }
            return count;
        }

        public static int StreakFor(Building_WorkTable table, RecipeDef recipe)
        {
            if (table == null || recipe == null) return 0;
            if (!Streaks.TryGetValue(table.thingIDNumber, out StreakState state)) return 0;
            return state.Recipe == recipe ? state.Streak : 0;
        }

        public static int CurrentStreak(Building_WorkTable table)
            => table != null && Streaks.TryGetValue(table.thingIDNumber, out StreakState state) ? state.Streak : 0;

        public static void RecordCompletion(Building_WorkTable table, RecipeDef recipe)
        {
            if (!IsGunsmithTable(table) || !IsRangedWeaponRecipe(recipe)) return;
            int next = StreakFor(table, recipe) + 1;
            Streaks[table.thingIDNumber] = new StreakState(recipe, Math.Min(next, MaxStreakCount));
        }

        public static float ExtraSpeedFactor(Building_WorkTable table, RecipeDef recipe)
        {
            if (!IsGunsmithTable(table) || !IsRangedWeaponRecipe(recipe)) return 0f;
            int facilities = Math.Min(ActiveFacilityCount(table), MaxFacilityCount);
            int streak = Math.Min(StreakFor(table, recipe), MaxStreakCount);
            return BaseMassProductionBonus + facilities * PerFacilityBonus + streak * PerStreakBonus;
        }

        public static string InspectLine(Building_WorkTable table)
        {
            int facilities = Math.Min(ActiveFacilityCount(table), MaxFacilityCount);
            int streak = Math.Min(CurrentStreak(table), MaxStreakCount);
            int bonusPercent = (int)Math.Round((BaseMassProductionBonus + facilities * PerFacilityBonus + streak * PerStreakBonus) * 100f);
            return "HD_Gunsmith_MassProduction".Translate(bonusPercent, facilities, streak).Resolve();
        }
    }

    public sealed class GameComponent_GunsmithMassProduction : GameComponent
    {
        public GameComponent_GunsmithMassProduction(Game game) { }

        public override void StartedNewGame() => GunsmithMassProduction.Clear();

        public override void LoadedGame() => GunsmithMassProduction.Clear();
    }

    [HarmonyPatch(typeof(Bill_Production), nameof(Bill_Production.Notify_IterationCompleted))]
    internal static class Patch_GunsmithMassProductionCompletion
    {
        private static void Postfix(Bill_Production __instance)
        {
            if (__instance?.billStack?.billGiver is Building_WorkTable table)
                GunsmithMassProduction.RecordCompletion(table, __instance.recipe);
        }
    }

    [HarmonyPatch(typeof(Toils_Recipe), nameof(Toils_Recipe.DoRecipeWork))]
    internal static class Patch_GunsmithMassProductionWork
    {
        private static void Postfix(Toil __result)
        {
            __result.AddPreTickAction(() =>
            {
                Pawn actor = __result.actor;
                if (actor?.jobs?.curDriver is not JobDriver_DoBill driver) return;
                RecipeDef recipe = driver.job?.bill?.recipe;
                if (!GunsmithMassProduction.IsRangedWeaponRecipe(recipe)) return;
                if (driver.job.targetA.Thing is not Building_WorkTable table || !GunsmithMassProduction.IsGunsmithTable(table)) return;
                float extra = GunsmithMassProduction.ExtraSpeedFactor(table, recipe);
                if (extra <= 0f || driver.workLeft <= 1f) return;
                float actorSpeed = recipe.workSpeedStat == null ? 1f : actor.GetStatValue(recipe.workSpeedStat);
                float speed = actorSpeed * table.GetStatValue(StatDefOf.WorkTableWorkSpeedFactor);
                if (speed > 0f)
                    driver.workLeft = Math.Max(1f, driver.workLeft - speed * extra);
            });
        }
    }

    [HarmonyPatch(typeof(ThingWithComps), nameof(ThingWithComps.GetInspectString))]
    internal static class Patch_GunsmithMassProductionInspect
    {
        private static void Postfix(ThingWithComps __instance, ref string __result)
        {
            if (__instance is not Building_WorkTable table || !GunsmithMassProduction.IsGunsmithTable(table)) return;
            string line = GunsmithMassProduction.InspectLine(table);
            if (line.NullOrEmpty()) return;
            __result = __result.NullOrEmpty() ? line : __result + "\n" + line;
        }
    }
}
