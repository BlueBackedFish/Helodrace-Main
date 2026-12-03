using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;
using Waylith.Math;
using Vector3 = System.Numerics.Vector3;
using Quaternion = System.Numerics.Quaternion;

namespace Helodrace
{
    /// <summary>
    /// Shoulder launchers carried slung on the back (Docs/BackSlungLaunchers.md): the launcher rides in the pawn's
    /// inventory beside the weapon in hand. Readying it takes <see cref="deployTicks"/> to unsling and bring it up, and
    /// the weapon in hand is stowed in its place; slinging it again takes <see cref="stowTicks"/> and brings the stowed
    /// weapon back. The deploy time is what sets it apart from an underbarrel launcher, which fires at once.
    /// </summary>
    public sealed class CompProperties_BackSlung : CompProperties
    {
        public int deployTicks = 120;
        public int stowTicks = 90;

        public CompProperties_BackSlung()
        {
            compClass = typeof(CompBackSlung);
        }
    }

    public sealed class CompBackSlung : ThingComp
    {
        private bool slung;
        private ThingWithComps stowedPrimary;

        public CompProperties_BackSlung Props => (CompProperties_BackSlung)props;

        /// <summary>Carried on the back of the pawn whose inventory holds it.</summary>
        public bool Slung => slung && parent.ParentHolder is Pawn_InventoryTracker;

        public Pawn Carrier => (parent.ParentHolder as Pawn_InventoryTracker)?.pawn;

        public void SetSlung(bool value)
        {
            slung = value;
        }

        /// <summary>The weapon put away while this launcher is in hand, still in the same pawn's inventory.</summary>
        public ThingWithComps StowedPrimaryOf(Pawn pawn)
            => stowedPrimary != null && pawn?.inventory?.innerContainer.Contains(stowedPrimary) == true ? stowedPrimary : null;

        public void SetStowedPrimary(ThingWithComps weapon)
        {
            stowedPrimary = weapon;
        }

        // Set down on a map it is no longer anyone's slung launcher.
        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            if (!respawningAfterLoad)
            {
                slung = false;
                stowedPrimary = null;
            }
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref slung, "backSlung");
            Scribe_References.Look(ref stowedPrimary, "backSlungStowedPrimary");
        }
    }

    public static class BackSlung
    {
        public const string ReadyJob = "HD_BackSlungReady";
        public const string StowJob = "HD_BackSlungStow";
        public const string TakeJob = "HD_BackSlungTake";

        /// <summary>The launcher slung on the pawn's back, or null.</summary>
        public static CompBackSlung SlungOn(Pawn pawn)
        {
            ThingOwner<Thing> inventory = pawn?.inventory?.innerContainer;
            if (inventory == null)
            {
                return null;
            }

            for (int i = 0; i < inventory.Count; i++)
            {
                CompBackSlung comp = inventory[i].TryGetComp<CompBackSlung>();
                if (comp != null && comp.Slung)
                {
                    return comp;
                }
            }

            return null;
        }

        /// <summary>The slung-type launcher in the pawn's hands, or null.</summary>
        public static CompBackSlung InHands(Pawn pawn) => pawn?.equipment?.Primary?.TryGetComp<CompBackSlung>();

        /// <summary>Unslings the launcher into the pawn's hands; the weapon in hand goes into the inventory.</summary>
        public static bool Ready(Pawn pawn)
        {
            CompBackSlung comp = SlungOn(pawn);
            if (comp == null || !(comp.parent is ThingWithComps launcher) || pawn.equipment == null)
            {
                return false;
            }

            ThingWithComps primary = pawn.equipment.Primary;
            if (primary != null && !pawn.equipment.TryTransferEquipmentToContainer(primary, pawn.inventory.innerContainer))
            {
                return false;
            }

            pawn.inventory.innerContainer.Remove(launcher);
            comp.SetSlung(false);
            comp.SetStowedPrimary(primary);
            pawn.equipment.AddEquipment(launcher);
            return true;
        }

        /// <summary>Slings the launcher in hand on the back and brings the stowed weapon back into the hands.</summary>
        public static bool Stow(Pawn pawn)
        {
            CompBackSlung comp = InHands(pawn);
            if (comp == null || SlungOn(pawn) != null || !(comp.parent is ThingWithComps launcher))
            {
                return false;
            }

            ThingWithComps stowed = comp.StowedPrimaryOf(pawn);
            if (!pawn.equipment.TryTransferEquipmentToContainer(launcher, pawn.inventory.innerContainer))
            {
                return false;
            }

            comp.SetSlung(true);
            comp.SetStowedPrimary(null);
            if (stowed != null)
            {
                pawn.inventory.innerContainer.Remove(stowed);
                pawn.equipment.AddEquipment(stowed);
            }

            return true;
        }

        /// <summary>Why the pawn cannot take <paramref name="launcher"/> on its back, or null.</summary>
        public static string TakeFailure(Pawn pawn, Thing launcher)
        {
            if (launcher?.TryGetComp<CompBackSlung>() == null)
            {
                return "HD_BackSlung_NotSlingable".Translate();
            }

            if (SlungOn(pawn) != null || InHands(pawn) != null)
            {
                return "HD_BackSlung_AlreadyCarrying".Translate();
            }

            return null;
        }

        /// <summary>Takes the launcher off the ground onto the pawn's back.</summary>
        public static bool Take(Pawn pawn, Thing launcher)
        {
            if (TakeFailure(pawn, launcher) != null || !launcher.Spawned)
            {
                return false;
            }

            Thing taken = launcher.SplitOff(1);
            if (taken.Spawned)
            {
                taken.DeSpawn();
            }

            if (!pawn.inventory.innerContainer.TryAdd(taken))
            {
                GenPlace.TryPlaceThing(taken, pawn.Position, pawn.Map, ThingPlaceMode.Near);
                return false;
            }

            taken.TryGetComp<CompBackSlung>().SetSlung(true);
            return true;
        }

        private static void Order(Pawn pawn, string jobDef, Thing target)
        {
            JobDef def = DefDatabase<JobDef>.GetNamedSilentFail(jobDef);
            if (def != null)
            {
                pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(def, target), JobTag.Misc);
            }
        }

        public static IEnumerable<Gizmo> Gizmos(Pawn pawn)
        {
            if (pawn?.Faction != Faction.OfPlayer || !pawn.IsColonistPlayerControlled || pawn.Downed)
            {
                yield break;
            }

            CompBackSlung slung = SlungOn(pawn);
            if (slung != null)
            {
                Thing launcher = slung.parent;
                yield return new Command_Action
                {
                    defaultLabel = "HD_BackSlung_Ready".Translate(launcher.LabelShortCap).ToString(),
                    defaultDesc = "HD_BackSlung_ReadyDesc".Translate(launcher.LabelShortCap,
                        slung.Props.deployTicks.ToStringSecondsFromTicks()).ToString(),
                    icon = launcher.def.uiIcon ?? BaseContent.BadTex,
                    action = () => Order(pawn, ReadyJob, launcher)
                };
            }

            CompBackSlung inHands = InHands(pawn);
            if (inHands != null)
            {
                Thing launcher = inHands.parent;
                ThingWithComps stowed = inHands.StowedPrimaryOf(pawn);
                Command_Action stow = new Command_Action
                {
                    defaultLabel = "HD_BackSlung_Stow".Translate(launcher.LabelShortCap).ToString(),
                    defaultDesc = (stowed != null
                        ? "HD_BackSlung_StowDescSwap".Translate(launcher.LabelShortCap, inHands.Props.stowTicks.ToStringSecondsFromTicks(), stowed.LabelShortCap)
                        : "HD_BackSlung_StowDesc".Translate(launcher.LabelShortCap, inHands.Props.stowTicks.ToStringSecondsFromTicks())).ToString(),
                    icon = launcher.def.uiIcon ?? BaseContent.BadTex,
                    action = () => Order(pawn, StowJob, launcher)
                };
                if (slung != null)
                {
                    stow.Disable("HD_BackSlung_AlreadyCarrying".Translate());
                }

                yield return stow;
            }
        }

        /// <summary>Back carry pose of a launcher: draw offset from the pawn's centre (x east, z north), angle and mirror.</summary>
        public static void BackPose(Rot4 facing, out Vector3 offset, out float angle, out bool flip, out bool behindBody)
        {
            switch (facing.AsInt)
            {
                case 0: // north: the back faces the viewer
                    offset = new Vector3(0.05f, 0f, 0.05f);
                    angle = -40f;
                    flip = false;
                    behindBody = false;
                    break;
                case 1: // east: the back is to the west
                    offset = new Vector3(-0.22f, 0f, 0.05f);
                    angle = -55f;
                    flip = true;
                    behindBody = true;
                    break;
                case 3: // west: mirror of east
                    offset = new Vector3(0.22f, 0f, 0.05f);
                    angle = 55f;
                    flip = false;
                    behindBody = true;
                    break;
                default: // south: the back faces away
                    offset = new Vector3(-0.05f, 0f, 0.1f);
                    angle = 40f;
                    flip = true;
                    behindBody = true;
                    break;
            }
        }
    }

    public sealed class JobDriver_BackSlungReady : JobDriver
    {
        private Thing Launcher => job.targetA.Thing;

        public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOn(() => BackSlung.SlungOn(pawn)?.parent != Launcher);
            CompBackSlung comp = Launcher?.TryGetComp<CompBackSlung>();
            Toil unsling = Toils_General.Wait(Math.Max(1, comp?.Props.deployTicks ?? 1));
            unsling.initAction = () => pawn.pather.StopDead();
            unsling.WithProgressBarToilDelay(TargetIndex.None);
            yield return unsling;
            yield return Toils_General.Do(() =>
            {
                if (!BackSlung.Ready(pawn))
                {
                    EndJobWith(JobCondition.Incompletable);
                }
            });
        }
    }

    public sealed class JobDriver_BackSlungStow : JobDriver
    {
        private Thing Launcher => job.targetA.Thing;

        public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOn(() => pawn.equipment?.Primary != Launcher || BackSlung.SlungOn(pawn) != null);
            CompBackSlung comp = Launcher?.TryGetComp<CompBackSlung>();
            Toil sling = Toils_General.Wait(Math.Max(1, comp?.Props.stowTicks ?? 1));
            sling.initAction = () => pawn.pather.StopDead();
            sling.WithProgressBarToilDelay(TargetIndex.None);
            yield return sling;
            yield return Toils_General.Do(() =>
            {
                if (!BackSlung.Stow(pawn))
                {
                    EndJobWith(JobCondition.Incompletable);
                }
            });
        }
    }

    public sealed class JobDriver_BackSlungTake : JobDriver
    {
        private Thing Launcher => job.targetA.Thing;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
            => pawn.Reserve(job.targetA, job, 1, 1, null, errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOn(() => BackSlung.TakeFailure(pawn, Launcher) != null);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.ClosestTouch);
            CompBackSlung comp = Launcher?.TryGetComp<CompBackSlung>();
            Toil sling = Toils_General.Wait(Math.Max(1, comp?.Props.stowTicks ?? 1));
            sling.WithProgressBarToilDelay(TargetIndex.A);
            yield return sling;
            yield return Toils_General.Do(() =>
            {
                if (!BackSlung.Take(pawn, Launcher))
                {
                    EndJobWith(JobCondition.Incompletable);
                }
            });
        }
    }

    /// <summary>Right-clicking a slung-type launcher on the ground offers to carry it on the back.</summary>
    public sealed class FloatMenuOptionProvider_BackSlungTake : FloatMenuOptionProvider
    {
        protected override bool Drafted => true;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;
        protected override bool RequiresManipulation => true;

        protected override FloatMenuOption GetSingleOptionFor(Thing clickedThing, FloatMenuContext context)
        {
            if (clickedThing?.TryGetComp<CompBackSlung>() == null || !clickedThing.Spawned)
            {
                return null;
            }

            Pawn actor = context.FirstSelectedPawn;
            string label = "HD_BackSlung_Take".Translate(clickedThing.LabelShort);
            string failure = BackSlung.TakeFailure(actor, clickedThing);
            if (failure != null)
            {
                return new FloatMenuOption(label + ": " + failure, null);
            }

            if (!actor.CanReach(clickedThing, PathEndMode.ClosestTouch, Danger.Deadly))
            {
                return new FloatMenuOption(label + ": " + "NoPath".Translate(), null);
            }

            if (!actor.CanReserve(clickedThing))
            {
                return new FloatMenuOption(label + ": " + "Reserved".Translate(), null);
            }

            return new FloatMenuOption(label, () =>
                actor.jobs.TryTakeOrderedJob(JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed(BackSlung.TakeJob), clickedThing), JobTag.Misc));
        }
    }

    /// <summary>A slung-type launcher is not equipped straight off the ground: it goes on the back first.</summary>
    [HarmonyPatch(typeof(FloatMenuOptionProvider_Equip), "GetSingleOptionFor")]
    public static class Patch_FloatMenuOptionProvider_Equip_BackSlung
    {
        [HarmonyPostfix]
        public static void Postfix(Thing clickedThing, ref FloatMenuOption __result)
        {
            if (__result != null && clickedThing?.TryGetComp<CompBackSlung>() != null)
            {
                __result = null;
            }
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.GetGizmos))]
    public static class Patch_Pawn_GetGizmos_BackSlung
    {
        [HarmonyPostfix]
        public static IEnumerable<Gizmo> Postfix(IEnumerable<Gizmo> values, Pawn __instance)
        {
            if (values != null)
            {
                foreach (Gizmo gizmo in values)
                {
                    yield return gizmo;
                }
            }

            foreach (Gizmo gizmo in BackSlung.Gizmos(__instance))
            {
                yield return gizmo;
            }
        }
    }

    /// <summary>Draws the slung launcher across the pawn's back, under the body when the back faces away.</summary>
    [HarmonyPatch(typeof(PawnRenderUtility), nameof(PawnRenderUtility.DrawEquipmentAndApparelExtras))]
    public static class Patch_PawnRenderUtility_BackSlung
    {
        private const float Scale = 0.85f;

        [HarmonyPostfix]
        public static void Postfix(Pawn pawn, UnityEngine.Vector3 drawPos, Rot4 facing, PawnRenderFlags flags)
        {
            if (pawn == null || pawn.Dead || (flags & PawnRenderFlags.Portrait) != 0)
            {
                return;
            }

            Thing launcher = BackSlung.SlungOn(pawn)?.parent;
            Graphic graphic = launcher?.Graphic;
            if (graphic == null)
            {
                return;
            }

            BackSlung.BackPose(facing, out Vector3 offset, out float angle, out bool flip, out bool behindBody);
            Vector3 at = drawPos.ToNative() + offset;
            at.Y += behindBody ? -0.0289f : 0.0289f;
            Vector3 scale = new Vector3(launcher.def.graphicData.drawSize.x * Scale, 1f, launcher.def.graphicData.drawSize.y * Scale);
            UnityEngine.Graphics.DrawMesh(flip ? MeshPool.plane10Flip : MeshPool.plane10,
                SpatialMath.CreateTransform(at, Quaternion.AngleAxis(angle, Vector3.UnitY), scale).ToGame(),
                graphic.MatSingleFor(launcher), 0);
        }
    }
}
