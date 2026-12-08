using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Helodrace.RaidAI
{
    /// <summary>
    /// AntiClumpGrid (design Step 1): per faction on this map, the shooting spots and move
    /// destinations its doctrine raiders claimed, and their fire lines toward the target.
    /// Stamped only when a spot is chosen; read in O(1) by the cast-position score and
    /// faded by stamp age, so there is no decay loop. FactionThreatGrid (Step 2): fields of
    /// fire of contacts the faction honestly observed or was told about, projected by rays
    /// from a capped queue at most once per tick. Not saved: both refill after a load.
    /// </summary>
    [DoctrineRaidAI]
    public sealed class MapComponent_RaidSpatialField : MapComponent
    {
        public const int ClumpLifetimeTicks = 480;
        public const int LineLifetimeTicks = 360;
        public const int ClumpRadius = 3;
        public const int MaxLineCells = 40;

        private static readonly int ClumpCells = GenRadial.NumCellsInRadius(ClumpRadius + 0.1f);

        // FactionThreatGrid (design Step 2): fields of fire of enemies the faction observed or
        // was told about, projected a few rays per tick from a capped queue.
        public const int ThreatLifetimeTicks = 600;
        public const int ThreatCastCooldownTicks = 180;
        public const int ThreatRayCount = 24;
        public const int MaxThreatRange = 32;
        public const int MaxPendingThreatCasts = 32;

        internal sealed class FactionField
        {
            public readonly int[] clumpTick, clumpOwner, lineTick, lineOwner;
            public readonly byte[] clumpStrength;
            public readonly byte[] threatStrength;
            public readonly int[] threatTick;
            // The last projection per contact, so one contact is cast at most once per cooldown.
            public readonly Dictionary<int, int> lastCastTickByTarget = new Dictionary<int, int>();

            public FactionField(int cellCount)
            {
                clumpTick = new int[cellCount];
                clumpOwner = new int[cellCount];
                clumpStrength = new byte[cellCount];
                lineTick = new int[cellCount];
                lineOwner = new int[cellCount];
                threatStrength = new byte[cellCount];
                threatTick = new int[cellCount];
            }
        }

        private struct ThreatCastRequest
        {
            public Faction faction;
            public int targetId;
            public IntVec3 origin;
            public int range;
            public byte weight;
            public int tick;
        }

        private readonly Queue<ThreatCastRequest> threatQueue = new Queue<ThreatCastRequest>();
        private static readonly float[] rayDx = new float[ThreatRayCount], rayDz = new float[ThreatRayCount];

        static MapComponent_RaidSpatialField()
        {
            for (int r = 0; r < ThreatRayCount; r++)
            {
                float angle = r * (2f * MathF.PI / ThreatRayCount);
                rayDx[r] = MathF.Cos(angle);
                rayDz[r] = MathF.Sin(angle);
            }
        }

        public int PendingThreatCasts => threatQueue.Count;

        private readonly int sizeX, sizeZ, cellCount;
        private readonly Dictionary<int, FactionField> fields = new Dictionary<int, FactionField>();

        public MapComponent_RaidSpatialField(Map map) : base(map)
        {
            sizeX = map.Size.x;
            sizeZ = map.Size.z;
            cellCount = sizeX * sizeZ;
        }

        public static MapComponent_RaidSpatialField For(Map map) => map?.GetComponent<MapComponent_RaidSpatialField>();

        private int Index(IntVec3 c) => c.z * sizeX + c.x;
        private bool InBounds(IntVec3 c) => (uint)c.x < (uint)sizeX && (uint)c.z < (uint)sizeZ;

        /// <summary>The faction's claims on this map, or null before its first claim.</summary>
        internal FactionField FieldOf(Faction faction) =>
            faction != null && fields.TryGetValue(faction.loadID, out FactionField field) ? field : null;

        /// <summary>The faction's claims, created on first use so a search can hold it for every cell.</summary>
        internal FactionField FieldFor(Faction faction)
        {
            if (faction == null) return null;
            if (!fields.TryGetValue(faction.loadID, out FactionField field)) fields[faction.loadID] = field = new FactionField(cellCount);
            return field;
        }

        private static byte StrengthAt(float radius) => radius <= 0.01f ? (byte)255 : radius <= 1.01f ? (byte)180 : radius <= 2.01f ? (byte)110 : (byte)60;

        /// <summary>Claims a spot, and the fire line from it toward the target when one is given.</summary>
        public void RecordPosition(Faction faction, int pawnId, IntVec3 pos, IntVec3 target, int tick)
        {
            if (faction == null || !InBounds(pos)) return;
            FactionField field = FieldFor(faction);

            for (int i = 0; i < ClumpCells; i++)
            {
                IntVec3 c = pos + GenRadial.RadialPattern[i];
                if (!InBounds(c)) continue;
                int idx = Index(c);
                byte strength = StrengthAt(GenRadial.RadialPatternRadii[i]);
                // Another pawn's stronger claim that has not faded below this one is kept.
                if (field.clumpOwner[idx] != pawnId && Faded(field.clumpStrength[idx], tick - field.clumpTick[idx], ClumpLifetimeTicks) > strength) continue;
                field.clumpStrength[idx] = strength;
                field.clumpTick[idx] = tick;
                field.clumpOwner[idx] = pawnId;
            }

            if (!target.IsValid || !target.InBounds(map) || target == pos) return;
            int dx = target.x - pos.x, dz = target.z - pos.z;
            IntVec3 side = Math.Abs(dx) >= Math.Abs(dz) ? new IntVec3(0, 0, 1) : new IntVec3(1, 0, 0);
            int stamped = 0;
            foreach (IntVec3 c in GenSight.PointsOnLineOfSight(pos, target))
            {
                if (stamped >= MaxLineCells) break;
                if (c.DistanceToSquared(pos) <= 1 || c.DistanceToSquared(target) <= 1) continue;
                StampLine(field, c, pawnId, tick);
                StampLine(field, c + side, pawnId, tick);
                StampLine(field, c - side, pawnId, tick);
                stamped++;
            }
        }

        private void StampLine(FactionField field, IntVec3 c, int pawnId, int tick)
        {
            if (!InBounds(c)) return;
            int idx = Index(c);
            field.lineTick[idx] = tick;
            field.lineOwner[idx] = pawnId;
        }

        private static float Faded(byte strength, int age, int lifetime) =>
            age < 0 || age >= lifetime ? 0f : strength * (1f - age / (float)lifetime);

        /// <summary>0..1: how strongly another raider of the faction has claimed the cell or its surroundings.</summary>
        public float ClumpPenalty(Faction faction, int pawnId, IntVec3 c, int tick) => ClumpPenalty(FieldOf(faction), pawnId, c, tick);

        internal float ClumpPenalty(FactionField field, int pawnId, IntVec3 c, int tick)
        {
            if (field == null || !InBounds(c)) return 0f;
            int idx = Index(c);
            if (field.clumpOwner[idx] == pawnId) return 0f;
            int age = tick - field.clumpTick[idx];
            if (age < 0 || age >= ClumpLifetimeTicks) return 0f;
            return field.clumpStrength[idx] * (1f / 255f) * (1f - age * (1f / ClumpLifetimeTicks));
        }

        /// <summary>0..1: whether the cell lies in another raider's recent fire line.</summary>
        public float FireLinePenalty(Faction faction, int pawnId, IntVec3 c, int tick) => FireLinePenalty(FieldOf(faction), pawnId, c, tick);

        internal float FireLinePenalty(FactionField field, int pawnId, IntVec3 c, int tick)
        {
            if (field == null || !InBounds(c)) return 0f;
            int idx = Index(c);
            if (field.lineOwner[idx] == pawnId) return 0f;
            int age = tick - field.lineTick[idx];
            if (age < 0 || age >= LineLifetimeTicks) return 0f;
            return 1f - age * (1f / LineLifetimeTicks);
        }

        private static byte ThreatWeightOf(ContactKind kind) => kind switch
        {
            ContactKind.Turret => 220,
            ContactKind.Vehicle => 200,
            ContactKind.Automatic => 180,
            ContactKind.Rifle => 130,
            _ => 100
        };

        /// <summary>
        /// Queues the projection of an observed or reported contact's field of fire. Melee and
        /// very short reach are skipped, and one contact is projected at most once per cooldown.
        /// </summary>
        public void QueueThreatCast(Faction faction, int targetId, IntVec3 origin, ContactKind kind, int range, int tick)
        {
            if (faction == null || kind == ContactKind.Melee || range <= 2 || !InBounds(origin)) return;
            if (threatQueue.Count >= MaxPendingThreatCasts) return;
            FactionField field = FieldFor(faction);
            // Contacts without an identity are throttled per cell.
            int key = targetId >= 0 ? targetId : -2 - Index(origin);
            if (field.lastCastTickByTarget.TryGetValue(key, out int last) && tick - last < ThreatCastCooldownTicks) return;
            field.lastCastTickByTarget[key] = tick;
            threatQueue.Enqueue(new ThreatCastRequest { faction = faction, targetId = targetId, origin = origin, range = range,
                weight = ThreatWeightOf(kind), tick = tick });
        }

        public override void MapComponentTick()
        {
            if (threatQueue.Count == 0) return;
            CastThreatRays(threatQueue.Dequeue());
        }

        // Rays stop at full-fillage edifices (walls, closed doors); cells keep the stronger of the
        // faded existing value and the new one.
        private void CastThreatRays(ThreatCastRequest req)
        {
            FactionField field = FieldFor(req.faction);
            if (field == null) return;
            int maxRange = Math.Min(req.range, MaxThreatRange);
            if (maxRange <= 0) return;
            EdificeGrid edifices = map.edificeGrid;
            byte[] strength = field.threatStrength;
            int[] stamp = field.threatTick;
            for (int r = 0; r < ThreatRayCount; r++)
            {
                float dx = rayDx[r], dz = rayDz[r];
                for (int s = 1; s <= maxRange; s++)
                {
                    int cx = req.origin.x + (int)MathF.Round(dx * s), cz = req.origin.z + (int)MathF.Round(dz * s);
                    if ((uint)cx >= (uint)sizeX || (uint)cz >= (uint)sizeZ) break;
                    int idx = cz * sizeX + cx;
                    Building edifice = edifices[idx];
                    if (edifice != null && edifice.def.Fillage == FillCategory.Full) break;
                    byte value = (byte)(req.weight * (1f - 0.35f * s / maxRange));
                    if (Faded(strength[idx], req.tick - stamp[idx], ThreatLifetimeTicks) >= value) continue;
                    strength[idx] = value;
                    stamp[idx] = req.tick;
                }
            }
        }

        /// <summary>0..1: how strongly a known enemy's field of fire covers the cell.</summary>
        public float ThreatPenalty(Faction faction, IntVec3 c, int tick) => ThreatPenalty(FieldOf(faction), c, tick);

        internal float ThreatPenalty(FactionField field, IntVec3 c, int tick)
        {
            if (field == null || !InBounds(c)) return 0f;
            int idx = Index(c);
            byte s = field.threatStrength[idx];
            if (s == 0) return 0f;
            int age = tick - field.threatTick[idx];
            if (age < 0 || age >= ThreatLifetimeTicks) return 0f;
            return s * (1f / 255f) * (1f - age * (1f / ThreatLifetimeTicks));
        }
    }

    /// <summary>
    /// The one doctrine hook on vanilla's shooting-position search. For doctrine raiders it
    /// keeps fatal funnels out through the validator and adjusts every cell's score with
    /// O(1) reads (friendly clumps, friendly fire lines, danger memory, cover by order);
    /// the chosen spot is then claimed in the spatial field. Other pawns pass untouched.
    /// </summary>
    [DoctrineRaidAI]
    [HarmonyPatch(typeof(CastPositionFinder), nameof(CastPositionFinder.TryFindCastPosition))]
    public static class Patch_RaidAI_CastPosition
    {
        // Scaled to vanilla's cast-position scores (~0.3-1.5). Penalties never take a valid cell
        // below MinValidScore, so they reorder cells but never make the search fail and re-run.
        public const float ClumpWeight = 0.45f, FireLineWeight = 0.55f, DangerWeight = 0.40f, ThreatWeight = 0.30f, SupportCoverWeight = 0.35f, HoldCoverWeight = 0.20f;
        public const float MinValidScore = 0.01f;

        // Search context for CastPositionPreference; the search runs on the main thread and does not nest.
        internal static bool active;
        internal static RaidMember activeMember;
        internal static MapComponent_RaidSpatialField activeField;
        internal static MapComponent_RaidSpatialField.FactionField activeFactionField;
        internal static MapComponent_RaidDanger activeDanger;
        internal static Map activeMap;
        internal static Faction activeFaction;
        internal static int activePawnId, activeTick;
        internal static IntVec3 activeTarget = IntVec3.Invalid;
        // The caster's suppression, read once per search (design 10.4: suppressed pawns favor cover).
        internal static SuppressionState activeSuppressionState;
        public const float PressedCoverWeight = 0.30f, PinnedCoverWeight = 0.50f;

        /// <summary>No search context is left behind after a search (checked by the raid AI audit).</summary>
        public static bool ContextCleared => !active && activeMember == null && activeField == null && activeFactionField == null && activeDanger == null
            && activeMap == null && activeFaction == null;

        public static void Prefix(ref CastPositionRequest newReq)
        {
            active = false;
            Pawn caster = newReq.caster;
            RaidMember member = GameComponent_RaidForces.Instance?.MemberOf(caster);
            if (member == null) return;
            Map map = caster.Map;
            if (map == null) return;
            MapComponent_RaidDanger danger = MapComponent_RaidDanger.For(map);
            HashSet<IntVec3> cells = danger?.FunnelCells(caster.Faction);
            if (cells != null && cells.Count > 0)
            {
                Func<IntVec3, bool> inner = newReq.validator;
                newReq.validator = inner == null ? c => !cells.Contains(c) : c => !cells.Contains(c) && inner(c);
            }
            activeField = MapComponent_RaidSpatialField.For(map);
            if (activeField == null) return;
            activeMember = member;
            activeDanger = danger;
            activeMap = map;
            activeFaction = caster.Faction;
            activeFactionField = activeField.FieldFor(activeFaction);
            activePawnId = caster.thingIDNumber;
            activeTick = GenTicks.TicksGame;
            activeTarget = newReq.target != null && newReq.target.Spawned && newReq.target.Map == map ? newReq.target.Position : IntVec3.Invalid;
            activeSuppressionState = SuppressionService.State(caster);
            active = true;
        }

        public static void Postfix(bool __result, ref IntVec3 dest)
        {
            if (active && __result && dest.IsValid)
                activeField?.RecordPosition(activeFaction, activePawnId, dest, activeTarget, activeTick);
        }

        public static void Finalizer()
        {
            active = false;
            activeMember = null;
            activeField = null;
            activeFactionField = null;
            activeDanger = null;
            activeMap = null;
            activeFaction = null;
            activeTarget = IntVec3.Invalid;
            activeSuppressionState = SuppressionState.Normal;
        }
    }

    [DoctrineRaidAI]
    [HarmonyPatch(typeof(CastPositionFinder), "CastPositionPreference")]
    public static class Patch_RaidAI_CastPositionPreference
    {
        public static void Postfix(IntVec3 c, ref float __result)
        {
            // Vanilla rejects cells at or below 0.001 (fire, out of range); nothing lifts them back.
            if (!Patch_RaidAI_CastPosition.active || __result <= 0.001f) return;
            MapComponent_RaidSpatialField.FactionField factionField = Patch_RaidAI_CastPosition.activeFactionField;
            if (factionField == null) return;
            int pawnId = Patch_RaidAI_CastPosition.activePawnId, tick = Patch_RaidAI_CastPosition.activeTick;
            MapComponent_RaidSpatialField field = Patch_RaidAI_CastPosition.activeField;
            float penalty = Patch_RaidAI_CastPosition.ClumpWeight * field.ClumpPenalty(factionField, pawnId, c, tick)
                + Patch_RaidAI_CastPosition.FireLineWeight * field.FireLinePenalty(factionField, pawnId, c, tick)
                + Patch_RaidAI_CastPosition.ThreatWeight * field.ThreatPenalty(factionField, c, tick);
            MapComponent_RaidDanger danger = Patch_RaidAI_CastPosition.activeDanger;
            if (danger != null)
            {
                byte d = danger.DangerAt(c);
                if (d > 0) penalty += Patch_RaidAI_CastPosition.DangerWeight * (d * (1f / 255f));
            }
            if (penalty > 0f) __result = MathF.Max(Patch_RaidAI_CastPosition.MinValidScore, __result - penalty);
            IntVec3 target = Patch_RaidAI_CastPosition.activeTarget;
            if (!target.IsValid) return;
            RaidOrder order = Patch_RaidAI_CastPosition.activeMember.order;
            float coverWeight = order == RaidOrder.Support ? Patch_RaidAI_CastPosition.SupportCoverWeight
                : order == RaidOrder.Hold ? Patch_RaidAI_CastPosition.HoldCoverWeight : 0f;
            SuppressionState suppression = Patch_RaidAI_CastPosition.activeSuppressionState;
            if (suppression == SuppressionState.Pinned) coverWeight = MathF.Max(coverWeight, Patch_RaidAI_CastPosition.PinnedCoverWeight);
            else if (suppression == SuppressionState.Pressed) coverWeight = MathF.Max(coverWeight, Patch_RaidAI_CastPosition.PressedCoverWeight);
            // One block-chance computation per cell, whichever weight wins.
            if (coverWeight > 0f)
                __result += coverWeight * CoverUtility.CalculateOverallBlockChance(c, target, Patch_RaidAI_CastPosition.activeMap);
        }
    }
}
