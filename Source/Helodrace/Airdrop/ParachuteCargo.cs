using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Waylith.Math;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;
using Quaternion = System.Numerics.Quaternion;
using Matrix4x4 = System.Numerics.Matrix4x4;

namespace Helodrace.Airdrop
{
    // Four-view 3D-rendered load sprite and its sling attachment points, projected from the model through
    // each of its 64-degree cameras (ArtSource/ParachuteCargo/configure.py writes these values).
    public class ParachuteLoadArt : DefModExtension
    {
        public string texPath;
        // Optional second layer rendered with the same cameras (for example a netted load on a platform).
        public string overlayTexPath;
        public float drawSize = 1.5f;
        public float drawOffsetZ;
        // XML authoring fields (game vectors): tile offsets from the ground origin, x right, z up the screen.
        public List<UnityEngine.Vector2> anchorsNorth = new List<UnityEngine.Vector2>(), anchorsEast = new List<UnityEngine.Vector2>(),
            anchorsSouth = new List<UnityEngine.Vector2>(), anchorsWest = new List<UnityEngine.Vector2>();

        public List<UnityEngine.Vector2> Anchors(Rot4 rotation) => rotation.AsInt switch
        { 0 => anchorsNorth, 1 => anchorsEast, 2 => anchorsSouth, _ => anchorsWest };
        public string TexPathFor(Rot4 rotation) => texPath + Suffix(rotation);
        public string OverlayPathFor(Rot4 rotation) => overlayTexPath + Suffix(rotation);
        private static string Suffix(Rot4 rotation) => "_" + rotation.AsInt switch
        { 0 => "north", 1 => "east", 2 => "south", _ => "west" };
        public static Rot4 Facing(float headingDegrees) =>
            new Rot4((int)MathF.Floor(((headingDegrees % 360 + 360) % 360 + 45) / 90) % 4);

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (new[] { anchorsNorth, anchorsEast, anchorsSouth, anchorsWest }.Any(a => a.Count == 0 || a.Count != anchorsNorth.Count))
                yield return "Every view needs the same non-zero number of sling anchors.";
        }
    }

    // General supplies descending under cargo parachutes. On touchdown the canopies are gone and the
    // bundle stays on the ground as a ParachuteSupplyBundle until a colonist opens it.
    public class ParachuteCargo : ThingWithComps, IThingHolder
    {
        public ParachuteLoadArt Art => def.GetModExtension<ParachuteLoadArt>();

        private ThingOwner<Thing> contents;
        private int elapsed;
        private Vector3 releaseOffset;
        private ParachuteRig rig;
        private readonly List<Vector3> hangPoints = new List<Vector3>();

        public ParachuteCargo() { contents = new ThingOwner<Thing>(this, false, LookMode.Deep); }
        public ThingOwner<Thing> Contents => contents;
        public int Elapsed => elapsed;
        public float CargoMass => contents.Sum(ParachuteDropUtility.Mass);
        public int CanopyCount => ParachuteDropUtility.CanopiesFor(CargoMass);
        public float Progress => Mathf.Clamp01(elapsed / (float)ParachuteDropMotion.DescentTicks);

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref contents, "parachuteCargo", this);
            Scribe_Values.Look(ref elapsed, "descentElapsed");
            NativeVectorScribe.Look(ref releaseOffset, "releaseOffset");
            if (Scribe.mode == LoadSaveMode.PostLoadInit && contents == null) contents = new ThingOwner<Thing>(this, false, LookMode.Deep);
        }

        // releaseGround: flat ground point under the load at release. delayTicks hides the bundle until
        // it leaves the aircraft, so a stick of bundles exits one after another.
        public void BeginDescent(Vector3 releaseGround, int delayTicks = 0)
        {
            Vector3 landing = Position.ToVector3Shifted().ToNative(); landing.Y = 0;
            releaseGround.Y = 0;
            releaseOffset = releaseGround - landing;
            elapsed = -Math.Max(0, delayTicks);
        }

        protected override void Tick()
        {
            base.Tick();
            if (contents.Count == 0) { Destroy(); return; }
            if (++elapsed < ParachuteDropMotion.DescentTicks) return;
            Land();
        }

        // The bag faces its flight direction; release lies behind the landing point.
        public Rot4 Facing => releaseOffset.LengthSquared() < 1e-6f ? Rot4.North
            : ParachuteLoadArt.Facing(MathF.Atan2(-releaseOffset.X, -releaseOffset.Z) * Mathf.Rad2Deg);

        private void Land()
        {
            Map map = Map; IntVec3 cell = ParachuteDropUtility.BundleCell(map, Position);
            var bundle = (ParachuteSupplyBundle)ThingMaker.MakeThing(ParachuteDropUtility.BundleDef);
            contents.TryTransferAllToContainer(bundle.Contents, false);
            Rot4 facing = Facing;
            Destroy(DestroyMode.Vanish);
            GenSpawn.Spawn(bundle, cell, map, facing, WipeMode.VanishOrMoveAside);
            FleckMaker.ThrowDustPuff(cell.ToVector3Shifted(), map, 1.4f);
        }

        protected override void DrawAt(UnityEngine.Vector3 gameDrawLoc, bool flip = false)
        {
            if (elapsed < 0 || contents.Count == 0) return;
            float progress = Progress;
            var sample = ParachuteDropMotion.At(progress);
            Vector3 landing = Position.ToVector3Shifted().ToNative(); landing.Y = 0;
            Vector3 ground = ParachuteDropMotion.GroundPosition(landing, releaseOffset, sample);
            Vector3 screen = ground + ParachuteRig.Project(Vector3.UnitY * sample.Height);
            float altitude = AltitudeLayer.Skyfaller.AltitudeFor();
            Vector3 riser = ParachuteDropMotion.RiserDirection(releaseOffset, progress);
            // The bundle swings under the clevis: a small screen-plane lean toward the canopies.
            float lean = Math.Clamp(-ParachuteRig.Project(riser).X * 12f, -10f, 10f) * sample.Opening;
            var art = Art;
            Rot4 facing = Facing;
            Matrix4x4 frame = Matrix4x4.CreateFromQuaternion(Quaternion.CreateFromAxisAngle(Vector3.UnitY, lean * Mathf.Deg2Rad)) *
                Matrix4x4.CreateTranslation(new Vector3(screen.X, altitude, screen.Z));
            Matrix4x4 sprite = Matrix4x4.CreateScale(new Vector3(art.drawSize, 1, art.drawSize)) *
                Matrix4x4.CreateTranslation(new Vector3(0, 0, art.drawOffsetZ)) * frame;
            Graphics.DrawMesh(MeshPool.plane10, sprite.ToGame(), MaterialPool.MatFrom(art.TexPathFor(facing), ShaderDatabase.Transparent), 0);
            hangPoints.Clear();
            foreach (var a in art.Anchors(facing)) hangPoints.Add(Vector3.Transform(new Vector3(a.x, 0, a.y), frame));
            rig ??= new ParachuteRig();
            rig.Draw(hangPoints, riser, ParachuteRigLayout.ForCanopies(CanopyCount, .8f), ParachuteDropUtility.Canopy,
                sample.Opening, sample.Alpha, altitude, elapsed);
        }

        public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
        {
            rig?.Dispose(); rig = null;
            base.Destroy(mode);
        }

        public override string GetInspectString()
        {
            string text = base.GetInspectString();
            string state = elapsed < 0 ? "HD_Airdrop_Releasing".Translate() :
                "HD_Airdrop_Descending".Translate((100f * Progress).ToString("F0"), CargoMass.ToString("N0"));
            return text.NullOrEmpty() ? state : text + "\n" + state;
        }

        public ThingOwner GetDirectlyHeldThings() => contents;
        public void GetChildHolders(List<IThingHolder> children) => ThingOwnerUtility.AppendThingHoldersFromThings(children, contents);
    }

    // A landed supply bundle: the 3D cargo bag on its plywood base, still strapped shut. Colonists open it
    // through the vanilla Open designation and job; the supplies are then set down around it.
    public class ParachuteSupplyBundle : Building, IOpenable, IThingHolder
    {
        public const int OpenDuration = 180;
        private ThingOwner<Thing> contents;

        public ParachuteSupplyBundle() { contents = new ThingOwner<Thing>(this, false, LookMode.Deep); }
        public ThingOwner<Thing> Contents => contents;
        public float CargoMass => contents.Sum(ParachuteDropUtility.Mass);

        public bool CanOpen => Spawned && contents.Count > 0;
        public int OpenTicks => OpenDuration;
        public bool OpenDesignated => Spawned && Map.designationManager.DesignationOn(this, DesignationDefOf.Open) != null;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref contents, "bundleContents", this);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && contents == null) contents = new ThingOwner<Thing>(this, false, LookMode.Deep);
        }

        public void Open()
        {
            if (!Spawned) return;
            Map map = Map; IntVec3 cell = Position;
            var things = contents.ToList();
            contents.Clear();
            Destroy(DestroyMode.Vanish);
            foreach (Thing thing in things)
                if (!GenPlace.TryPlaceThing(thing, cell, map, ThingPlaceMode.Near))
                    GenSpawn.Spawn(thing, CellFinder.RandomClosewalkCellNear(cell, map, 6), map);
        }

        // Never lose the supplies with the bag (fire, damage, cleanup): they spill around it.
        public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
        {
            Map map = MapHeld; IntVec3 cell = PositionHeld;
            base.Destroy(mode);
            if (contents.Count > 0 && map != null) contents.TryDropAll(cell, map, ThingPlaceMode.Near);
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos()) yield return gizmo;
            if (!CanOpen || OpenDesignated) yield break;
            yield return new Command_Action
            {
                defaultLabel = "DesignatorOpen".Translate(),
                defaultDesc = "DesignatorOpenDesc".Translate(),
                icon = ContentFinder<Texture2D>.Get("UI/Designators/Open"),
                action = () => Map.designationManager.AddDesignation(new Designation(this, DesignationDefOf.Open)),
            };
        }

        public override string GetInspectString()
        {
            string text = base.GetInspectString();
            string state = "HD_Airdrop_BundleContents".Translate(CargoMass.ToString("N0"), contents.ContentsString);
            return text.NullOrEmpty() ? state : text + "\n" + state;
        }

        public ThingOwner GetDirectlyHeldThings() => contents;
        public void GetChildHolders(List<IThingHolder> children) => ThingOwnerUtility.AppendThingHoldersFromThings(children, contents);
    }

    public static class ParachuteDropUtility
    {
        // One G-12 class cargo canopy per bundle; bundles are split at this mass.
        public const float BundleMassLimit = 1000;
        public const float CanopyMassRating = 450;
        public const float StickSpacing = 2.5f;
        public const int StickIntervalTicks = 12;
        public const float LandingSearchRadius = 12;
        // Load leaves the aircraft this far behind the drop point, matching the C-17 tail offset.
        public const float DefaultReleaseDistance = 6;

        public static ParachuteCanopyDef Canopy => DefDatabase<ParachuteCanopyDef>.GetNamed("HD_CargoCanopy");
        public static ThingDef CargoDef => DefDatabase<ThingDef>.GetNamed("HD_ParachuteCargo");
        public static ThingDef BundleDef => DefDatabase<ThingDef>.GetNamed("HD_SupplyBundle");

        public static float Mass(Thing thing) => thing.GetStatValue(StatDefOf.Mass) * thing.stackCount;
        public static int CanopiesFor(float mass) => Math.Clamp(Mathf.CeilToInt(mass / CanopyMassRating), 1, 3);

        public static bool CanLand(Map map, IntVec3 cell) =>
            map != null && cell.InBounds(map) && !cell.Roofed(map) && cell.Standable(map) && !cell.Fogged(map);

        public static IntVec3 LandingCell(Map map, IntVec3 cell)
        {
            if (CanLand(map, cell)) return cell;
            foreach (IntVec3 candidate in GenRadial.RadialCellsAround(cell, LandingSearchRadius, false))
                if (CanLand(map, candidate)) return candidate;
            return IntVec3.Invalid;
        }

        // Where a landed bundle rests: a landable cell with no building and no items, near the touchdown.
        public static IntVec3 BundleCell(Map map, IntVec3 cell)
        {
            bool Free(IntVec3 c) => CanLand(map, c) && c.GetFirstBuilding(map) == null && c.GetFirstItem(map) == null;
            if (Free(cell)) return cell;
            foreach (IntVec3 candidate in GenRadial.RadialCellsAround(cell, LandingSearchRadius, false))
                if (Free(candidate)) return candidate;
            IntVec3 landing = LandingCell(map, cell);
            return landing.IsValid ? landing : cell;
        }

        // Splits loose items into bundles of at most BundleMassLimit, splitting heavy stacks.
        public static List<List<Thing>> MakeBundles(IEnumerable<Thing> things, float limit = BundleMassLimit)
        {
            var bundles = new List<List<Thing>>();
            List<Thing> current = null; float mass = 0;
            foreach (Thing original in things.Where(t => t != null && !(t is Pawn)).ToList())
            {
                Thing thing = original;
                while (thing != null)
                {
                    float unit = thing.GetStatValue(StatDefOf.Mass);
                    if (current == null || mass >= limit - .001f) { current = new List<Thing>(); bundles.Add(current); mass = 0; }
                    int fit = unit <= 0 ? thing.stackCount : Math.Max(current.Count == 0 ? 1 : 0, Mathf.FloorToInt((limit - mass) / unit));
                    if (fit <= 0) { current = null; continue; }
                    if (fit >= thing.stackCount) { current.Add(thing); mass += unit * thing.stackCount; thing = null; }
                    else { Thing part = thing.SplitOff(fit); current.Add(part); mass += unit * fit; current = null; }
                }
            }
            return bundles;
        }

        // Ground speed of the releasing aircraft assumed when the caller gives none (tiles per tick).
        public const float DefaultReleaseSpeed = StickSpacing * .4f / StickIntervalTicks;

        // Approximate number of bundles MakeBundles will form, without splitting anything.
        public static int BundleCountEstimate(IEnumerable<Thing> things) =>
            Math.Max(1, Mathf.CeilToInt(things.Where(t => t != null && !(t is Pawn)).Sum(Mass) / BundleMassLimit));

        // Distance from the stick's centre back to its first bundle's landing point.
        public static float HalfStickLength(int bundles) => (Math.Max(1, bundles) - 1) / 2f * StickSpacing;

        // Drops the items as a stick of parachute bundles laid along the heading, centred on cell.
        // Items must not be spawned or held. releaseGround is the flat ground point under the first
        // bundle as it leaves the aircraft; without one the drop starts DefaultReleaseDistance behind.
        // releaseSpeed is the aircraft's ground speed in tiles per tick: each later bundle leaves the
        // same door intervalTicks later, that much further along the track.
        public static List<ParachuteCargo> Drop(Map map, IntVec3 cell, IEnumerable<Thing> things, float headingDegrees,
            Vector3? releaseGround = null, float releaseSpeed = DefaultReleaseSpeed, int intervalTicks = StickIntervalTicks)
        {
            var result = new List<ParachuteCargo>();
            if (map == null) return result;
            var bundles = MakeBundles(things);
            var forward = new Vector3(MathF.Sin(headingDegrees * Mathf.Deg2Rad), 0, MathF.Cos(headingDegrees * Mathf.Deg2Rad));
            Vector3 center = cell.ToVector3Shifted().ToNative(); center.Y = 0;
            Vector3 firstRelease = releaseGround ?? center - forward * DefaultReleaseDistance;
            firstRelease.Y = 0;
            for (int i = 0; i < bundles.Count; i++)
            {
                float along = (i - (bundles.Count - 1) / 2f) * StickSpacing;
                Vector3 point = center + forward * along;
                IntVec3 target = new IntVec3((int)MathF.Floor(point.X), 0, (int)MathF.Floor(point.Z)).ClampInsideMap(map);
                IntVec3 landing = LandingCell(map, target);
                if (!landing.IsValid) landing = target;
                var cargo = (ParachuteCargo)ThingMaker.MakeThing(CargoDef);
                GenSpawn.Spawn(cargo, landing, map);
                foreach (Thing thing in bundles[i]) cargo.Contents.TryAdd(thing, false);
                // Each bundle leaves the same aircraft point later, so it is released further along the track.
                cargo.BeginDescent(firstRelease + forward * (i * intervalTicks * releaseSpeed), i * intervalTicks);
                result.Add(cargo);
            }
            return result;
        }
    }
}
