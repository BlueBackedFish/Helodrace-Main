using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Helodrace.RaidAI
{
    /// <summary>Builds a raid force: plan complete units, then generate one pawn per billet.</summary>
    public static class RaidForceGenerator
    {
        public static RaidDoctrineDef DoctrineOf(Faction faction) =>
            faction?.def?.GetModExtension<RaidDoctrineExtension>()?.doctrine;

        public static bool AppliesTo(PawnGroupMakerParms parms) =>
            parms != null && parms.groupKind == PawnGroupKindDefOf.Combat && parms.raidStrategy != null
            && !parms.inhabitants && DoctrineOf(parms.faction) != null;

        public static List<RaidForcePlanner.Candidate<RaidUnitDef>> Candidates(RaidDoctrineDef doctrine) =>
            doctrine.raidUnits.Where(unit => unit != null)
                .Select(unit => new RaidForcePlanner.Candidate<RaidUnitDef>(unit, unit.PointCost, unit.Personnel)).ToList();

        public static int PersonnelCap(RaidDoctrineDef doctrine) =>
            RaidSettings.LimitToOnePlatoon ? doctrine.onePlatoonPersonnel : int.MaxValue;

        public static RaidForcePlanner.Plan<RaidUnitDef> Plan(RaidDoctrineDef doctrine, float points) =>
            RaidForcePlanner.Build(Candidates(doctrine), points, doctrine.pointTolerance, PersonnelCap(doctrine));

        public static IEnumerable<PawnKindDef> KindsOf(RaidUnitDef unit)
        {
            foreach (RaidBillet billet in unit.billets)
                for (int i = 0; i < billet.count; i++) yield return billet.pawnKind;
            foreach (RaidChildUnit child in unit.children)
                for (int i = 0; i < child.count; i++)
                    foreach (PawnKindDef kind in KindsOf(child.unit)) yield return kind;
        }

        /// <summary>The mission seed of a force: the raid's own seed if it has one, else its id with the world seed.</summary>
        public static int MissionSeed(int forceId, int? raidSeed) =>
            raidSeed ?? Gen.HashCombineInt(forceId, Find.World?.info?.Seed ?? 0);

        public static List<Pawn> Generate(PawnGroupMakerParms parms, out RaidForce force)
        {
            RaidDoctrineDef doctrine = DoctrineOf(parms.faction);
            RaidForcePlanner.Plan<RaidUnitDef> plan = Plan(doctrine, parms.points);
            var pawns = new List<Pawn>();
            force = null;
            if (plan.Units.Count == 0) return pawns;
            GameComponent_RaidForces registry = GameComponent_RaidForces.Instance
                ?? throw new InvalidOperationException("The doctrine raid AI registry is not installed.");

            var result = new RaidForce
            {
                id = registry.AllocateId(), faction = parms.faction, doctrine = doctrine, createdTick = GenTicks.TicksGame,
                points = plan.Points, spent = plan.Spent, supportPoints = plan.Support
            };
            var numbers = new Dictionary<RaidUnitDef, int>();
            foreach (RaidUnitDef unitDef in plan.Units)
                result.roots.Add(BuildUnit(unitDef, "F" + result.id, numbers));

            if (parms.seed.HasValue) Rand.PushState(parms.seed.Value);
            try
            {
                // The whole tree exists before any pawn is generated.
                foreach (RaidUnit unit in result.AllUnits)
                    foreach (RaidMember member in unit.members)
                    {
                        member.pawn = GeneratePawn(parms, unit.def.billets[member.billetIndex]);
                        pawns.Add(member.pawn);
                    }
                if (parms.forceOneDowned && pawns.Count > 0) HealthUtility.DamageUntilDowned(pawns[0]);
                if (RaidPlaybooks.EnableAutoMissionSelection)
                    RaidPlaybooks.TrySetMission(result, RaidPlaybooks.PickMission(doctrine, MissionSeed(result.id, parms.seed)));
                registry.Register(result);
                force = result;
                return pawns;
            }
            catch
            {
                foreach (Pawn pawn in pawns) if (!pawn.Destroyed) pawn.Destroy(DestroyMode.Vanish);
                throw;
            }
            finally
            {
                if (parms.seed.HasValue) Rand.PopState();
            }
        }

        private static RaidUnit BuildUnit(RaidUnitDef def, string parentId, Dictionary<RaidUnitDef, int> numbers)
        {
            numbers.TryGetValue(def, out int number);
            numbers[def] = ++number;
            var unit = new RaidUnit { def = def, number = number, id = parentId + "/" + def.defName + "#" + number };
            for (int index = 0; index < def.billets.Count; index++)
                for (int i = 0; i < def.billets[index].count; i++)
                    unit.members.Add(new RaidMember { billetIndex = index });
            // Child numbering restarts under each parent: 1st squad's Alpha, Bravo...
            var childNumbers = new Dictionary<RaidUnitDef, int>();
            foreach (RaidChildUnit child in def.children)
                for (int i = 0; i < child.count; i++)
                    unit.children.Add(BuildUnit(child.unit, unit.id, childNumbers));
            return unit;
        }

        private static Pawn GeneratePawn(PawnGroupMakerParms parms, RaidBillet billet)
        {
            Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(billet.pawnKind,
                parms.faction, PawnGenerationContext.NonPlayer, parms.tile,
                forceGenerateNewPawn: true, allowDead: false, allowDowned: false,
                mustBeCapableOfViolence: true, forceAddFreeWarmLayerIfNeeded: false,
                allowFood: parms.raidStrategy.pawnsCanBringFood, inhabitant: false,
                fixedIdeo: parms.ideo,
                developmentalStages: parms.raidAgeRestriction?.developmentStage ?? DevelopmentalStage.Adult,
                biologicalAgeRange: parms.raidAgeRestriction?.ageRange));
            Equip(pawn, billet);
            return pawn;
        }

        public static void Equip(Pawn pawn, RaidBillet billet)
        {
            if (billet.onlyIssuedGear)
            {
                foreach (Apparel apparel in pawn.apparel?.WornApparel.ToList() ?? new List<Apparel>())
                    if (!pawn.kindDef.apparelRequired.NullOrEmpty() && !pawn.kindDef.apparelRequired.Contains(apparel.def))
                    {
                        pawn.apparel.Remove(apparel);
                        apparel.Destroy(DestroyMode.Vanish);
                    }
                foreach (Thing item in pawn.inventory?.innerContainer.ToList() ?? new List<Thing>())
                    if (item.def.ingestible == null)
                    {
                        pawn.inventory.innerContainer.Remove(item);
                        item.Destroy(DestroyMode.Vanish);
                    }
            }
            if (billet.weaponPreset != null)
                ModernWar.Patch_PawnGenerator_ModularLoadout.ApplyWeapon(pawn,
                    new ModernWar.ModularPawnKindLoadout { weaponPreset = billet.weaponPreset });
            else if (billet.weapon != null && pawn.equipment != null)
            {
                pawn.equipment.DestroyAllEquipment();
                var weapon = (ThingWithComps)ThingMaker.MakeThing(billet.weapon, GenStuff.DefaultStuffFor(billet.weapon));
                pawn.equipment.AddEquipment(weapon);
            }
            foreach (ThingDef apparelDef in billet.apparel)
            {
                if (pawn.apparel == null) break;
                if (ThingMaker.MakeThing(apparelDef, GenStuff.DefaultStuffFor(apparelDef)) is Apparel apparel)
                    pawn.apparel.Wear(apparel, false);
            }
            foreach (ThingDefCountClass entry in billet.inventory)
                AddToInventory(pawn, entry.thingDef, entry.count, packed: false);
            foreach (ThingDefCountClass entry in billet.packedBuildings)
                AddToInventory(pawn, entry.thingDef, entry.count, packed: true);
        }

        private static void AddToInventory(Pawn pawn, ThingDef def, int count, bool packed)
        {
            if (pawn.inventory?.innerContainer == null || def == null) return;
            int left = count;
            while (left > 0)
            {
                Thing thing = ThingMaker.MakeThing(def, GenStuff.DefaultStuffFor(def));
                if (packed) thing = MinifyUtility.MakeMinified(thing);
                else thing.stackCount = Math.Min(left, def.stackLimit);
                left -= thing.stackCount;
                if (!pawn.inventory.innerContainer.TryAdd(thing)) thing.Destroy(DestroyMode.Vanish);
            }
        }
    }

    [DoctrineRaidAI]
    [HarmonyPatch(typeof(PawnGroupMakerUtility), nameof(PawnGroupMakerUtility.GeneratePawns))]
    public static class Patch_RaidAI_GeneratePawns
    {
        public static bool Prefix(PawnGroupMakerParms parms, ref IEnumerable<Pawn> __result)
        {
            if (!RaidForceGenerator.AppliesTo(parms)) return true;
            __result = RaidForceGenerator.Generate(parms, out _);
            return false;
        }
    }

    [DoctrineRaidAI]
    [HarmonyPatch(typeof(PawnGroupMakerUtility), nameof(PawnGroupMakerUtility.GeneratePawnKindsExample))]
    public static class Patch_RaidAI_PawnKindsExample
    {
        public static bool Prefix(PawnGroupMakerParms parms, ref IEnumerable<PawnKindDef> __result)
        {
            if (!RaidForceGenerator.AppliesTo(parms)) return true;
            __result = RaidForceGenerator.Plan(RaidForceGenerator.DoctrineOf(parms.faction), parms.points)
                .Units.SelectMany(RaidForceGenerator.KindsOf).ToList();
            return false;
        }
    }

    // A raid that cannot afford one complete unit is raised to the cheapest unit.
    [DoctrineRaidAI]
    [HarmonyPatch(typeof(RaidStrategyWorker), nameof(RaidStrategyWorker.MinimumPoints))]
    public static class Patch_RaidAI_MinimumPoints
    {
        public static bool Prefix(Faction faction, PawnGroupKindDef groupKind, ref float __result)
        {
            RaidDoctrineDef doctrine = RaidForceGenerator.DoctrineOf(faction);
            if (groupKind != PawnGroupKindDefOf.Combat || doctrine == null) return true;
            __result = RaidForcePlanner.MinimumPoints(RaidForceGenerator.Candidates(doctrine), doctrine.pointTolerance);
            return false;
        }
    }
}
