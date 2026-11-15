using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Waylith.Math;
using Vector3 = System.Numerics.Vector3;

namespace Helodrace.Airdrop
{
    // A supply bundle on its way down from an aircraft: under parachutes (ParachuteCargo) or in free fall
    // (FreeDropCargo). It is spawned on its landing cell, hidden until it leaves the aircraft, and on
    // touchdown becomes a closed ParachuteSupplyBundle that colonists open.
    public abstract class AirdropCargo : ThingWithComps, IThingHolder
    {
        protected ThingOwner<Thing> contents;
        protected int elapsed;
        // Flat ground offset from the landing point to the release point.
        protected Vector3 releaseOffset;

        protected AirdropCargo() { contents = new ThingOwner<Thing>(this, false, LookMode.Deep); }
        public ThingOwner<Thing> Contents => contents;
        public int Elapsed => elapsed;
        public float CargoMass => contents.Sum(ParachuteDropUtility.Mass);
        public abstract int DescentTicks { get; }
        // The closed bundle this cargo becomes on the ground.
        public abstract ThingDef LandedDef { get; }
        public float Progress => Mathf.Clamp01(elapsed / (float)DescentTicks);
        public Vector3 Landing { get { Vector3 v = Position.ToVector3Shifted().ToNative(); v.Y = 0; return v; } }

        // The bag faces its flight direction; release lies behind the landing point.
        public Rot4 Facing => releaseOffset.LengthSquared() < 1e-6f ? Rot4.North
            : ParachuteLoadArt.Facing(MathF.Atan2(-releaseOffset.X, -releaseOffset.Z) * Mathf.Rad2Deg);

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
            releaseGround.Y = 0;
            releaseOffset = releaseGround - Landing;
            elapsed = -Math.Max(0, delayTicks);
        }

        protected override void Tick()
        {
            base.Tick();
            if (contents.Count == 0) { Destroy(); return; }
            if (++elapsed < DescentTicks) return;
            Land();
        }

        private void Land()
        {
            Map map = Map; IntVec3 cell = ParachuteDropUtility.BundleCell(map, Position);
            var bundle = (ParachuteSupplyBundle)ThingMaker.MakeThing(LandedDef);
            contents.TryTransferAllToContainer(bundle.Contents, false);
            Rot4 facing = Facing;
            Destroy(DestroyMode.Vanish);
            GenSpawn.Spawn(bundle, cell, map, facing, WipeMode.VanishOrMoveAside);
            Touchdown(map, cell);
        }

        protected virtual void Touchdown(Map map, IntVec3 cell) => FleckMaker.ThrowDustPuff(cell.ToVector3Shifted(), map, 1.4f);

        public ThingOwner GetDirectlyHeldThings() => contents;
        public void GetChildHolders(List<IThingHolder> children) => ThingOwnerUtility.AppendThingHoldersFromThings(children, contents);
    }
}
