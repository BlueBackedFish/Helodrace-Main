using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Waylith.Math;
using Vector3 = System.Numerics.Vector3;
using Quaternion = System.Numerics.Quaternion;
using Color = Waylith.Math.Color;
using Verse;
using Verse.Sound;

namespace Helodrace
{
    /// <summary>Payload module fitted to an FPV drone; it decides what the drone can do (Docs/Drone_Flight.md).</summary>
    public enum FpvModule
    {
        None,
        Heat,
        He,
        MortarDrop,
        TargetAcquisition
    }

    /// <summary>Per-module items, sprite suffixes and warhead figures [game].</summary>
    public static class FpvModules
    {
        public const string FiberSpoolDefName = "HD_FPVFiberSpool";
        public const float PartsRadius = 8f;
        public const float RadioRange = 44.9f;
        public const float FiberRange = 89.9f;
        public const int MaxDropRounds = 1;
        public const float SpotterRadius = 12f;
        public const float SpottedScatterFactor = 0.35f;

        public static readonly FpvModule[] Fittable = { FpvModule.Heat, FpvModule.He, FpvModule.MortarDrop, FpvModule.TargetAcquisition };

        public static string ItemDefName(FpvModule module) => module switch
        {
            FpvModule.Heat => "HD_FPVModule_HEAT",
            FpvModule.He => "HD_FPVModule_HE",
            FpvModule.MortarDrop => "HD_FPVModule_MortarDrop",
            FpvModule.TargetAcquisition => "HD_FPVModule_TargetAcquisition",
            _ => null
        };

        public static ThingDef ItemDef(FpvModule module)
        {
            string name = ItemDefName(module);
            return name == null ? null : DefDatabase<ThingDef>.GetNamedSilentFail(name);
        }

        public static string Label(FpvModule module) => ("HD_FpvModule_" + module).Translate().ToString();

        public static bool IsWarhead(FpvModule module) => module == FpvModule.Heat || module == FpvModule.He;

        private const string FragmentDefName = "HD_Projectile_M67Fragment";
        private static ModernWar.FragmentationGrenadeExtension heFragments;
        private static ModernWar.FragmentationGrenadeExtension heatFragments;

        /// <summary>
        /// Fragments thrown by a strike warhead [game]. HE: a block charge with a heavy anti-personnel fragment
        /// field like a large hand grenade. HEAT: only the thin warhead casing breaks up, a short, sparse burst.
        /// </summary>
        public static ModernWar.FragmentationGrenadeExtension WarheadFragments(FpvModule module)
        {
            ThingDef fragment = DefDatabase<ThingDef>.GetNamedSilentFail(FragmentDefName);
            if (fragment == null)
            {
                return null;
            }

            if (module == FpvModule.He)
            {
                return heFragments ??= new ModernWar.FragmentationGrenadeExtension
                {
                    fragmentProjectile = fragment, fragmentCount = 64, virtualFragmentCount = 400, radius = 12f, minimumRangeFactor = 0.5f,
                    targetedFragmentFraction = 0.65f, closeAimMultiplier = 1.9f, edgeAimMultiplier = 0.3f,
                    minimumTargetedAimChance = 0.4f, longRangeFragmentFraction = 0.2f, longRangeRadius = 18f,
                    longRangeMinimumFactor = 0.7f
                };
            }

            if (module == FpvModule.Heat)
            {
                return heatFragments ??= new ModernWar.FragmentationGrenadeExtension
                {
                    fragmentProjectile = fragment, fragmentCount = 20, virtualFragmentCount = 120, radius = 6f, minimumRangeFactor = 0.45f,
                    targetedFragmentFraction = 0.5f, closeAimMultiplier = 1.6f, edgeAimMultiplier = 0.3f,
                    minimumTargetedAimChance = 0.35f, longRangeFragmentFraction = 0.1f, longRangeRadius = 9f,
                    longRangeMinimumFactor = 0.7f
                };
            }

            return null;
        }

        /// <summary>Throws fragments from a burst; <paramref name="caster"/> must still be spawned (it aims them).</summary>
        public static void ThrowFragments(IntVec3 cell, Map map, ModernWar.FragmentationGrenadeExtension fragments, Thing caster)
        {
            if (fragments == null || map == null || caster == null || !caster.Spawned)
            {
                return;
            }

            try
            {
                ModernWar.GrenadeExplosionEffectUtility.ThrowFragments(cell, map, fragments, null, caster);
            }
            catch (Exception exception)
            {
                Log.ErrorOnce("Helodrace: FPV fragments failed: " + exception, 97160410);
            }
        }

        /// <summary>Blast and direct-hit figures of the two strike warheads.</summary>
        public static void Warhead(FpvModule module, out float radius, out int damage, out float penetration, out int directDamage, out float directPenetration)
        {
            if (module == FpvModule.Heat)
            {
                // Shaped charge: a small blast but a deep, concentrated hit on what it strikes.
                radius = 1.2f; damage = 30; penetration = 0.8f; directDamage = 160; directPenetration = 4.5f;
            }
            else
            {
                // Fragmentation: a wide blast against people in the open, little against armour.
                radius = 2.8f; damage = 70; penetration = 0.5f; directDamage = 40; directPenetration = 0.5f;
            }
        }

        public const float DropCaliberMinMm = 40f;
        public const float DropCaliberMaxMm = 60f;

        /// <summary>
        /// A round light enough for an Archer-size drone's drop release: an explosive projectile whose ammunition
        /// category carries a 40-60 mm caliber (rockets excluded), such as the 40 mm grenades.
        /// </summary>
        public static bool IsDropRound(ThingDef def)
        {
            ProjectileProperties projectile = def?.projectileWhenLoaded?.projectile;
            if (projectile == null || projectile.explosionRadius <= 0f || def.thingCategories == null)
            {
                return false;
            }

            foreach (ThingCategoryDef category in def.thingCategories)
            {
                if (category.defName.IndexOf("Rocket", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    continue;
                }

                string caliber = category.GetModExtension<AmmoCaliberExtension>()?.caliber;
                if (CaliberMillimetres(caliber) is float mm && mm >= DropCaliberMinMm && mm <= DropCaliberMaxMm)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Leading number of a caliber written in millimetres ("40×46mm" -> 40); null for inch or unknown.</summary>
        public static float? CaliberMillimetres(string caliber)
        {
            if (caliber.NullOrEmpty() || caliber.IndexOf("mm", StringComparison.OrdinalIgnoreCase) < 0)
            {
                return null;
            }

            int length = 0;
            while (length < caliber.Length && (char.IsDigit(caliber[length]) || caliber[length] == '.'))
            {
                length++;
            }

            return length > 0 && float.TryParse(caliber.Substring(0, length), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out float value) ? value : null;
        }

        /// <summary>Removes up to <paramref name="count"/> matching items lying within the parts radius.</summary>
        public static int TakeNear(Thing at, Func<Thing, bool> match, int count, out ThingDef takenDef)
        {
            takenDef = null;
            Map map = at.Map;
            int taken = 0;
            int cells = GenRadial.NumCellsInRadius(PartsRadius);
            for (int i = 0; i < cells && taken < count; i++)
            {
                IntVec3 cell = at.Position + GenRadial.RadialPattern[i];
                if (!cell.InBounds(map))
                {
                    continue;
                }

                List<Thing> things = cell.GetThingList(map);
                for (int j = things.Count - 1; j >= 0 && taken < count; j--)
                {
                    Thing thing = things[j];
                    if (thing.def.category != ThingCategory.Item || thing.IsForbidden(Faction.OfPlayer) || !match(thing)
                        || takenDef != null && thing.def != takenDef)
                    {
                        continue;
                    }

                    takenDef ??= thing.def;
                    int take = Math.Min(count - taken, thing.stackCount);
                    thing.SplitOff(take).Destroy(DestroyMode.Vanish);
                    taken += take;
                }
            }

            return taken;
        }

        public static int CountNear(Thing at, Func<Thing, bool> match)
        {
            int total = 0;
            int cells = GenRadial.NumCellsInRadius(PartsRadius);
            for (int i = 0; i < cells; i++)
            {
                IntVec3 cell = at.Position + GenRadial.RadialPattern[i];
                if (!cell.InBounds(at.Map))
                {
                    continue;
                }

                foreach (Thing thing in cell.GetThingList(at.Map))
                {
                    if (thing.def.category == ThingCategory.Item && !thing.IsForbidden(Faction.OfPlayer) && match(thing))
                    {
                        total += thing.stackCount;
                    }
                }
            }

            return total;
        }

        public static void Drop(ThingDef def, int count, IntVec3 near, Map map)
        {
            if (def == null || count <= 0 || map == null)
            {
                return;
            }

            Thing thing = ThingMaker.MakeThing(def);
            thing.stackCount = count;
            GenPlace.TryPlaceThing(thing, near, map, ThingPlaceMode.Near);
        }

        /// <summary>True when a hovering target-acquisition drone watches <paramref name="cell"/>.</summary>
        public static bool IsSpotted(Map map, IntVec3 cell)
        {
            ThingDef flyingDef = DefDatabase<ThingDef>.GetNamedSilentFail(FpvDrone.FlyingDefName);
            if (map == null || flyingDef == null || !cell.IsValid)
            {
                return false;
            }

            foreach (Thing thing in map.listerThings.ThingsOfDef(flyingDef))
            {
                if (thing is FpvDrone drone && drone.IsSpotting && drone.Position.InHorDistOf(cell, SpotterRadius))
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>
    /// An FPV drone standing on the ground as a building. It holds the fitted module, a fiber-optic spool and the
    /// mortar rounds of a drop module. Its launch command swaps it for a flying <see cref="FpvDrone"/>, which
    /// carries this building and sets it down again when it lands.
    /// </summary>
    public class Building_FpvDrone : Building
    {
        private const string TexturePrefix = "Weapons/ModernWar/Drones/HD_FPVDrone";
        private static readonly Dictionary<string, Graphic> Graphics = new Dictionary<string, Graphic>();

        private FpvModule module;
        private bool fiber;
        private ThingDef roundDef;
        private int rounds;

        public FpvModule Module => module;
        public bool Fiber => fiber;
        public int Rounds => rounds;
        public ThingDef RoundDef => roundDef;
        public float ControlRange => fiber ? FpvModules.FiberRange : FpvModules.RadioRange;

        /// <summary>Texture suffix of this fit: module, rounds left on a drop release, then the spool.</summary>
        public string VariantSuffix
        {
            get
            {
                string suffix = module switch
                {
                    FpvModule.Heat => "_HEAT",
                    FpvModule.He => "_HE",
                    FpvModule.MortarDrop => "_Drop" + Math.Clamp(rounds, 0, FpvModules.MaxDropRounds),
                    FpvModule.TargetAcquisition => "_Acq",
                    _ => ""
                };
                return fiber ? suffix + "_Fiber" : suffix;
            }
        }

        public override Graphic Graphic => VariantGraphic(TexturePrefix + VariantSuffix, ShaderDatabase.Cutout, def.graphicData.drawSize);

        public static Graphic VariantGraphic(string texPath, Shader shader, Vector2 drawSize)
        {
            string key = texPath + "|" + shader.name;
            if (!Graphics.TryGetValue(key, out Graphic graphic))
            {
                graphic = GraphicDatabase.Get<Graphic_Multi>(texPath, shader, drawSize, new Color(1f, 1f, 1f, 1f).ToGame());
                Graphics[key] = graphic;
            }

            return graphic;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref module, "fpvModule", FpvModule.None);
            Scribe_Values.Look(ref fiber, "fpvFiber");
            Scribe_Defs.Look(ref roundDef, "fpvRoundDef");
            Scribe_Values.Look(ref rounds, "fpvRounds");
        }

        public void Notify_RoundReleased()
        {
            rounds = Math.Max(0, rounds - 1);
            if (rounds == 0)
            {
                roundDef = null;
            }
        }

        /// <summary>The fiber is paid out in flight; the spool cannot be wound back.</summary>
        public void Notify_FlightEnded()
        {
            fiber = false;
        }

        public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
        {
            // Dismantled or destroyed on the ground: the fitted parts are lost with it unless deconstructed.
            if (mode == DestroyMode.Deconstruct && Spawned)
            {
                FpvModules.Drop(FpvModules.ItemDef(module), module == FpvModule.None ? 0 : 1, Position, Map);
                FpvModules.Drop(roundDef, rounds, Position, Map);
                FpvModules.Drop(DefDatabase<ThingDef>.GetNamedSilentFail(FpvModules.FiberSpoolDefName), fiber ? 1 : 0, Position, Map);
            }

            base.Destroy(mode);
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos())
            {
                yield return gizmo;
            }

            if (Faction != Faction.OfPlayer)
            {
                yield break;
            }

            yield return new Command_Action
            {
                defaultLabel = "HD_FpvDrone_Launch_Label".Translate().ToString(),
                defaultDesc = "HD_FpvDrone_Launch_Desc".Translate(ControlRange.ToString("0.#")).ToString(),
                icon = def.uiIcon ?? BaseContent.BadTex,
                action = BeginLaunchTargeting
            };

            yield return new Command_Action
            {
                defaultLabel = "HD_FpvModule_Change_Label".Translate(FpvModules.Label(module)).ToString(),
                defaultDesc = "HD_FpvModule_Change_Desc".Translate(FpvModules.PartsRadius.ToString("0")).ToString(),
                icon = (FpvModules.ItemDef(module) ?? FpvModules.ItemDef(FpvModule.Heat))?.uiIcon ?? BaseContent.BadTex,
                action = OpenModuleMenu
            };

            ThingDef spoolDef = DefDatabase<ThingDef>.GetNamedSilentFail(FpvModules.FiberSpoolDefName);
            yield return new Command_Action
            {
                defaultLabel = (fiber ? "HD_FpvFiber_Remove_Label" : "HD_FpvFiber_Fit_Label").Translate().ToString(),
                defaultDesc = "HD_FpvFiber_Desc".Translate(FpvModules.PartsRadius.ToString("0"), FpvModules.FiberRange.ToString("0.#"),
                    FpvModules.RadioRange.ToString("0.#")).ToString(),
                icon = spoolDef?.uiIcon ?? BaseContent.BadTex,
                action = ToggleFiber
            };

            if (module == FpvModule.MortarDrop)
            {
                Command_Action load = new Command_Action
                {
                    defaultLabel = "HD_FpvDrop_Load_Label".Translate().ToString(),
                    defaultDesc = "HD_FpvDrop_Load_Desc".Translate(FpvModules.PartsRadius.ToString("0")).ToString(),
                    icon = roundDef?.uiIcon ?? ContentFinder<Texture2D>.Get("UI/Commands/LaunchReport", false) ?? BaseContent.BadTex,
                    action = LoadRounds
                };
                if (rounds >= FpvModules.MaxDropRounds)
                {
                    load.Disable("HD_FpvDrop_Full".Translate());
                }

                yield return load;
            }
        }

        public override string GetInspectString()
        {
            List<string> lines = new List<string>();
            string text = base.GetInspectString();
            if (!text.NullOrEmpty())
            {
                lines.Add(text);
            }

            lines.Add("HD_FpvDrone_Inspect_Module".Translate(FpvModules.Label(module)).ToString());
            if (module == FpvModule.MortarDrop)
            {
                lines.Add("HD_FpvDrone_Inspect_Rounds".Translate(rounds, roundDef?.label ?? "-").ToString());
            }

            if (fiber)
            {
                lines.Add("HD_FpvDrone_Inspect_Fiber".Translate().ToString());
            }

            return string.Join("\n", lines);
        }

        private void OpenModuleMenu()
        {
            List<FloatMenuOption> options = new List<FloatMenuOption>();
            foreach (FpvModule option in FpvModules.Fittable)
            {
                if (option == module)
                {
                    continue;
                }

                ThingDef itemDef = FpvModules.ItemDef(option);
                int nearby = itemDef == null ? 0 : FpvModules.CountNear(this, thing => thing.def == itemDef);
                string label = "HD_FpvModule_Option".Translate(FpvModules.Label(option), nearby).ToString();
                FpvModule chosen = option;
                options.Add(nearby > 0 ? new FloatMenuOption(label, () => Fit(chosen)) : new FloatMenuOption(label, null));
            }

            if (module != FpvModule.None)
            {
                options.Add(new FloatMenuOption("HD_FpvModule_Remove".Translate().ToString(), () => Fit(FpvModule.None)));
            }

            Find.WindowStack.Add(new FloatMenu(options));
        }

        private void Fit(FpvModule next)
        {
            ThingDef nextDef = FpvModules.ItemDef(next);
            if (next != FpvModule.None && FpvModules.TakeNear(this, thing => thing.def == nextDef, 1, out _) == 0)
            {
                Messages.Message("HD_FpvModule_NoneNearby".Translate(FpvModules.Label(next), FpvModules.PartsRadius.ToString("0")), this,
                    MessageTypeDefOf.RejectInput, false);
                return;
            }

            FpvModules.Drop(FpvModules.ItemDef(module), module == FpvModule.None ? 0 : 1, Position, Map);
            FpvModules.Drop(roundDef, rounds, Position, Map);
            roundDef = null;
            rounds = 0;
            module = next;
            SoundDefOf.Click.PlayOneShotOnCamera();
        }

        private void ToggleFiber()
        {
            ThingDef spoolDef = DefDatabase<ThingDef>.GetNamedSilentFail(FpvModules.FiberSpoolDefName);
            if (fiber)
            {
                FpvModules.Drop(spoolDef, 1, Position, Map);
                fiber = false;
                return;
            }

            if (spoolDef == null || FpvModules.TakeNear(this, thing => thing.def == spoolDef, 1, out _) == 0)
            {
                Messages.Message("HD_FpvFiber_None".Translate(FpvModules.PartsRadius.ToString("0")), this, MessageTypeDefOf.RejectInput, false);
                return;
            }

            fiber = true;
        }

        private void LoadRounds()
        {
            int room = FpvModules.MaxDropRounds - rounds;
            ThingDef loaded = roundDef;
            int taken = FpvModules.TakeNear(this, thing => FpvModules.IsDropRound(thing.def) && (loaded == null || thing.def == loaded), room, out ThingDef takenDef);
            if (taken == 0)
            {
                Messages.Message("HD_FpvDrop_NoRounds".Translate(FpvModules.PartsRadius.ToString("0")), this, MessageTypeDefOf.RejectInput, false);
                return;
            }

            roundDef = takenDef;
            rounds += taken;
        }

        private void BeginLaunchTargeting()
        {
            Map map = Map;
            IntVec3 origin = Position;
            float range = ControlRange;
            bool things = FpvModules.IsWarhead(module) || module == FpvModule.MortarDrop && rounds > 0;
            Find.Targeter.BeginTargeting(new TargetingParameters
            {
                canTargetLocations = true,
                canTargetBuildings = things,
                canTargetItems = false,
                canTargetPawns = things,
                validator = target => target.Cell.InBounds(map) && target.Cell.InHorDistOf(origin, range)
            }, target =>
            {
                if (Spawned && Map == map)
                {
                    Launch(target);
                }
            }, target => GenDraw.DrawRadiusRing(origin, range));
            MapComponent_PersistentTargetingOverlay.Set(map, target => GenDraw.DrawRadiusRing(origin, range));
        }

        public void Launch(LocalTargetInfo target)
        {
            ThingDef flyingDef = DefDatabase<ThingDef>.GetNamedSilentFail(FpvDrone.FlyingDefName);
            if (flyingDef == null)
            {
                Log.ErrorOnce("Helodrace: " + FpvDrone.FlyingDefName + " ThingDef is missing.", 97160401);
                return;
            }

            Map map = Map;
            IntVec3 cell = Position;
            bool wasSelected = Find.Selector.IsSelected(this);
            DeSpawn();
            if (!(GenSpawn.Spawn(ThingMaker.MakeThing(flyingDef), cell, map) is FpvDrone drone))
            {
                Log.ErrorOnce("Helodrace: " + FpvDrone.FlyingDefName + " does not use the FpvDrone thingClass.", 97160402);
                GenSpawn.Spawn(this, cell, map, Rotation);
                return;
            }

            drone.Launch(this, target);
            SoundDef.Named("HD_DroneFlight_Start").PlayOneShot(new TargetInfo(cell, map));
            if (wasSelected)
            {
                Find.Selector.Select(drone, playSound: false, forceDesignatorDeselect: false);
            }
        }
    }

    /// <summary>A round released from an FPV drone: it falls for a moment and bursts as that projectile would.</summary>
    public class FpvDroppedRound : ThingWithComps
    {
        public const string DefName = "HD_FPVDroppedRound";
        private const int FallTicks = 24;
        private const float FallHeight = 1.4f;

        private ThingDef roundDef;
        private Vector3 start;
        private int ticks;

        public void Release(ThingDef round, Vector3 from)
        {
            roundDef = round;
            start = from;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Defs.Look(ref roundDef, "roundDef");
            NativeVectorScribe.Look(ref start, "start");
            Scribe_Values.Look(ref ticks, "ticks");
        }

        protected override void Tick()
        {
            base.Tick();
            if (++ticks < FallTicks || Map == null)
            {
                return;
            }

            Map map = Map;
            IntVec3 cell = Position;
            ProjectileProperties projectile = roundDef?.projectileWhenLoaded?.projectile;
            // The round's own fragmentation, as when it is fired (the 60mm M720 has it; 40mm grenades do not).
            FpvModules.ThrowFragments(cell, map, roundDef?.projectileWhenLoaded?.GetModExtension<ModernWar.FragmentationGrenadeExtension>(), this);
            Destroy(DestroyMode.Vanish);
            if (projectile != null)
            {
                GenExplosion.DoExplosion(cell, map, Math.Max(0.9f, projectile.explosionRadius), projectile.damageDef ?? DamageDefOf.Bomb, null,
                    projectile.GetDamageAmount(null), projectile.GetArmorPenetration(null), projectile.soundExplode,
                    postExplosionSpawnThingDef: projectile.postExplosionSpawnThingDef, postExplosionSpawnChance: projectile.postExplosionSpawnChance,
                    postExplosionSpawnThingCount: projectile.postExplosionSpawnThingCount, postExplosionGasType: projectile.postExplosionGasType);
            }
        }

        protected override void DrawAt(UnityEngine.Vector3 drawLoc, bool flip = false)
        {
            Graphic graphic = roundDef?.projectileWhenLoaded?.graphic ?? roundDef?.graphic;
            if (graphic == null)
            {
                return;
            }

            float fall = Math.Clamp(ticks / (float)FallTicks, 0f, 1f);
            Vector3 position = start;
            position.Y = AltitudeLayer.MoteOverhead.AltitudeFor();
            position.Z += (1f - fall * fall) * FallHeight;
            float size = 0.7f;
            Graphics.DrawMesh(MeshPool.plane10, SpatialMath.CreateTransform(position, Quaternion.AngleAxis(180f, Vector3.UnitY),
                new Vector3(size, 1f, size)).ToGame(), graphic.MatSingle, 0);
        }
    }

    /// <summary>
    /// Target acquisition: shells aimed at ground a hovering acquisition drone watches land closer. Vanilla forced
    /// misses (mortars, artillery) and the mod's long-range fire scatter are scaled by
    /// <see cref="FpvModules.SpottedScatterFactor"/>.
    /// </summary>
    [HarmonyPatch(typeof(Verb_LaunchProjectile), "TryCastShot")]
    public static class Patch_VerbLaunchProjectile_TryCastShot_FpvSpotter
    {
        [ThreadStatic] internal static Map shotMap;
        [ThreadStatic] internal static IntVec3 shotCell;

        public static void Prefix(Verb_LaunchProjectile __instance)
        {
            shotMap = __instance?.Caster?.Map;
            shotCell = __instance?.CurrentTarget.Cell ?? IntVec3.Invalid;
        }

        public static void Finalizer()
        {
            shotMap = null;
            shotCell = IntVec3.Invalid;
        }
    }

    [HarmonyPatch(typeof(VerbUtility), nameof(VerbUtility.CalculateAdjustedForcedMiss))]
    public static class Patch_VerbUtility_CalculateAdjustedForcedMiss_FpvSpotter
    {
        public static void Postfix(ref float __result)
        {
            Map map = Patch_VerbLaunchProjectile_TryCastShot_FpvSpotter.shotMap;
            if (__result > 0f && map != null && FpvModules.IsSpotted(map, Patch_VerbLaunchProjectile_TryCastShot_FpvSpotter.shotCell))
            {
                __result *= FpvModules.SpottedScatterFactor;
            }
        }
    }

    [HarmonyPatch(typeof(LongRangeFireUtility), nameof(LongRangeFireUtility.ScatterCell))]
    public static class Patch_LongRangeFire_ScatterCell_FpvSpotter
    {
        public static void Prefix(IntVec3 center, Map map, ref float radius)
        {
            if (FpvModules.IsSpotted(map, center))
            {
                radius *= FpvModules.SpottedScatterFactor;
            }
        }
    }
}
