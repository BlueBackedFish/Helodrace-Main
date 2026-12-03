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

        /// <summary>Weapons a generated pawn is given in hand when its launcher goes on the back; one is picked at random.</summary>
        public List<ThingDef> aiSidearms = new List<ThingDef>();

        /// <summary>Non-player pawns ready it against any enemy in range, not only vehicles, buildings and groups.</summary>
        public bool aiAnyTarget;

        /// <summary>Non-player pawns do not ready it against a target closer than this.</summary>
        public float aiMinDistance = 6f;

        public CompProperties_BackSlung()
        {
            compClass = typeof(CompBackSlung);
        }
    }

    public sealed class CompBackSlung : ThingComp
    {
        private bool slung;
        private ThingWithComps stowedPrimary;
        private bool aiSpent;

        // Non-player AI bookkeeping; only the spent flag outlives a save.
        internal int aiLastWorthTick = -1;
        internal int aiUnusableSince = -1;

        /// <summary>A non-player pawn found it unable to fire for long enough to give up on it.</summary>
        public bool AiSpent
        {
            get => aiSpent;
            set => aiSpent = value;
        }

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
            Scribe_Values.Look(ref aiSpent, "backSlungAiSpent");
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

    /// <summary>
    /// Non-player pawns with a slung launcher: generated with it on the back and a rifle in hand, they ready it against a
    /// vehicle, mechanoid, building or bunched enemies in range (or anyone in range, for <see cref="CompProperties_BackSlung.aiAnyTarget"/>),
    /// and sling it again once nothing has been worth it for a while or it has stayed unable to fire.
    /// </summary>
    public static class BackSlungAI
    {
        private const int StowAfterTicks = 600;
        private const int SpentAfterTicks = 900;
        private const float GroupRadius = 4f;
        private const int GroupSize = 3;

        private static bool Applies(Pawn pawn)
            => pawn != null && pawn.Spawned && !pawn.Downed && pawn.Faction?.IsPlayer != true && pawn.equipment != null
                && pawn.inventory != null && pawn.jobs != null;

        /// <summary>Puts a launcher generated in a pawn's hands on its back and gives it a sidearm from the launcher's list.</summary>
        public static void SlingGenerated(Pawn pawn)
        {
            CompBackSlung comp = BackSlung.InHands(pawn);
            if (comp == null || !(comp.parent is ThingWithComps launcher) || pawn.inventory == null
                || !pawn.equipment.TryTransferEquipmentToContainer(launcher, pawn.inventory.innerContainer))
            {
                return;
            }

            comp.SetSlung(true);
            comp.SetStowedPrimary(null);
            if (comp.Props.aiSidearms.NullOrEmpty())
            {
                return;
            }

            ThingDef def = comp.Props.aiSidearms.RandomElement();
            ThingWithComps sidearm = (ThingWithComps)ThingMaker.MakeThing(def, def.MadeFromStuff ? GenStuff.DefaultStuffFor(def) : null);
            pawn.equipment.AddEquipment(sidearm);
        }

        /// <summary>A job to ready or sling the launcher, or null to leave the fight AI's own choice.</summary>
        public static Job JobFor(Pawn pawn, Thing target = null)
        {
            if (!Applies(pawn))
            {
                return null;
            }

            string current = pawn.CurJobDef?.defName;
            if (current == BackSlung.ReadyJob || current == BackSlung.StowJob)
            {
                return null;
            }

            target = target ?? pawn.mindState?.enemyTarget;
            int now = Find.TickManager.TicksGame;
            CompBackSlung held = BackSlung.InHands(pawn);
            if (held != null)
            {
                Verb verb = held.parent.TryGetComp<CompEquippable>()?.PrimaryVerb;
                bool usable = verb != null && verb.Available();
                if (usable)
                {
                    held.aiUnusableSince = -1;
                }
                else if (held.aiUnusableSince < 0)
                {
                    held.aiUnusableSince = now;
                }
                else if (now - held.aiUnusableSince >= SpentAfterTicks)
                {
                    held.AiSpent = true;
                }

                if (!held.AiSpent && Worth(held, pawn, target))
                {
                    held.aiLastWorthTick = now;
                    return null;
                }

                if (held.aiLastWorthTick < 0)
                {
                    held.aiLastWorthTick = now;
                }

                bool idle = now - held.aiLastWorthTick >= StowAfterTicks;
                if ((held.AiSpent || idle) && held.StowedPrimaryOf(pawn) != null && BackSlung.SlungOn(pawn) == null)
                {
                    return Make(BackSlung.StowJob, held.parent);
                }

                return null;
            }

            CompBackSlung slung = BackSlung.SlungOn(pawn);
            if (slung != null && !slung.AiSpent && Worth(slung, pawn, target))
            {
                slung.aiLastWorthTick = now;
                slung.aiUnusableSince = -1;
                return Make(BackSlung.ReadyJob, slung.parent);
            }

            return null;
        }

        private static Job Make(string jobDef, Thing launcher)
        {
            JobDef def = DefDatabase<JobDef>.GetNamedSilentFail(jobDef);
            return def == null ? null : JobMaker.MakeJob(def, launcher);
        }

        /// <summary>Whether <paramref name="target"/> is worth the launcher: in its range and, unless any target will do, armour or a group.</summary>
        public static bool Worth(CompBackSlung comp, Pawn pawn, Thing target)
        {
            if (target == null || !target.Spawned || target.Map != pawn.Map)
            {
                return false;
            }

            VerbProperties verb = comp.parent.def.Verbs?.FirstOrDefault(v => !v.IsMeleeAttack);
            if (verb == null)
            {
                return false;
            }

            float distance = pawn.Position.DistanceTo(target.Position);
            if (distance > verb.range || distance < Math.Max(verb.minRange, comp.Props.aiMinDistance))
            {
                return false;
            }

            if (comp.Props.aiAnyTarget || target is Building)
            {
                return true;
            }

            if (!(target is Pawn victim))
            {
                return false;
            }

            if (!victim.RaceProps.IsFlesh)
            {
                return true;
            }

            int bunched = 0;
            IReadOnlyList<Pawn> pawns = pawn.Map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn other = pawns[i];
                if (!other.Downed && other.HostileTo(pawn) && other.Position.InHorDistOf(target.Position, GroupRadius) && ++bunched >= GroupSize)
                {
                    return true;
                }
            }

            return false;
        }
    }

    [HarmonyPatch(typeof(PawnGenerator), "GenerateGearFor", new[] { typeof(Pawn), typeof(PawnGenerationRequest) })]
    public static class Patch_PawnGenerator_BackSlung
    {
        [HarmonyPostfix]
        public static void Postfix(Pawn pawn) => BackSlungAI.SlingGenerated(pawn);
    }

    /// <summary>The fight AI readies or slings a launcher before choosing how to attack.</summary>
    [HarmonyPatch(typeof(JobGiver_AIFightEnemy), "TryGiveJob")]
    public static class Patch_JobGiver_AIFightEnemy_BackSlung
    {
        [HarmonyPostfix]
        public static void Postfix(Pawn pawn, ref Job __result)
        {
            Job sling = BackSlungAI.JobFor(pawn);
            if (sling != null)
            {
                __result = sling;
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
