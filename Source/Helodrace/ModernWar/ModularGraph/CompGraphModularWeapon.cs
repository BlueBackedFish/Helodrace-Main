using System;
using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.Sound;

namespace Helodrace.ModernWar.ModularGraph
{
    public sealed class CompProperties_GraphModularWeapon : CompProperties
    {
        public CompProperties_GraphModularWeapon() => compClass = typeof(CompGraphModularWeapon);
    }

    /// <summary>The magazine of a graph rifle as an ammunition integration sees it.</summary>
    public struct GraphMagazineReading
    {
        /// <summary>Rounds left in the inserted magazine.</summary>
        public int rounds;
        /// <summary>One of the frame's <see cref="GraphAmmoOption.ammo"/> to draw the rounds as, or null for <see cref="CompGraphModularWeapon.Ammo"/>.</summary>
        public ThingDef ammo;
    }

    /// <summary>Stores the installed part graph and gas setting of an experimental rifle.</summary>
    public sealed class CompGraphModularWeapon : ThingComp, ISharpshooterModeSource
    {
        private List<GraphWeaponPartDef> parts = new List<GraphWeaponPartDef>();
        private Dictionary<string, int> partSteps = new Dictionary<string, int>();
        private float gasSetting = 1f;
        private ThingDef ammo;
        private ThingDef secondaryAmmo;
        private GraphWeaponAssembly assembly;
        private GraphWeaponPerformance performance;
        private GraphGripResult setupGrip;
        private GraphRoleResult setupRole;
        /// <summary>The role the player picked among close candidates; null follows the top score.</summary>
        private GraphWeaponRoleDef roleChoice;
        private int lastShotTick = -100000;
        private GraphGunshotSettings gunshot;
        private string gunshotKey;
        // The tree-modding launcher part standing behind an installed launcher (its chamber and ammunition choice).
        private Thing launcherThing;
        private bool launcherResolved;

        /// <summary>Report settings; rebuilt only after parts or gas change, so the cached report is reused.</summary>
        public GraphGunshotSettings GunshotSettings
        {
            get
            {
                if (gunshot == null)
                {
                    gunshot = GraphGunshotSettings.From(this);
                    gunshotKey = gunshot.Key;
                }
                return gunshot;
            }
        }

        public string GunshotKey
        {
            get
            {
                _ = GunshotSettings;
                return gunshotKey;
            }
        }

        public GraphWeaponFrameDef Frame => GraphWeaponFrameDef.For(parent.def);
        public IReadOnlyList<GraphWeaponPartDef> Parts => parts;
        public IReadOnlyDictionary<string, int> PartSteps => partSteps;

        public float GasSetting
        {
            get => gasSetting;
            set
            {
                gasSetting = GasAdjustable ? Mathf.Clamp(value, GraphWeaponPerformance.MinGasSetting, GraphWeaponPerformance.MaxGasSetting) : 1f;
                performance = null;
                InvalidateStats();
                gunshot = null;
                NotifyChanged();
            }
        }

        public GraphWeaponAssembly Assembly => assembly ??= GraphWeaponAssembly.Solve(parts, partSteps);

        /// <summary>True when an adjustable gas block is fitted; only then can the gas setting leave the factory setting.</summary>
        public bool GasAdjustable => GraphWeaponPerformance.GasAdjustable(Assembly);

        /// <summary>Chamber and ammunition of the installed underbarrel launcher, if there is one.</summary>
        public CompModularUnderbarrelLauncher Launcher
        {
            get
            {
                if (!launcherResolved)
                {
                    ThingDef wanted = null;
                    foreach (GraphPartNode node in Assembly.Supported)
                        if (node.def.launcher != null) wanted = node.def.launcher;
                    if (wanted == null) launcherThing = null;
                    else if (launcherThing?.def != wanted) launcherThing = ThingMaker.MakeThing(wanted);
                    launcherResolved = true;
                }
                return launcherThing?.TryGetComp<CompModularUnderbarrelLauncher>();
            }
        }

        /// <summary>Active bore diameter in mm of the installed barrel (or frame default).</summary>
        public float ActiveBoreMm => GraphAmmo.ActiveBoreMm(Frame, Assembly);

        /// <summary>True when the installed barrel chambers a big-bore cartridge such as .458 SOCOM.</summary>
        public bool IsBigBore => GraphAmmo.IsBigBore(Frame, Assembly);

        /// <summary>True when the cartridge last fired (or else the loaded one) has low gas pressure (e.g. X12 XREP) requiring manual bolt cycling.</summary>
        public bool ManualCycleActive
        {
            get
            {
                ThingDef activeProj = parent?.TryGetComp<CompPersonalMagazine>()?.FiredProjectile ?? ProjectileOverride;
                return activeProj?.GetModExtension<ShotgunProjectileExtension>()?.manualCycle == true;
            }
        }

        /// <summary>Casing texture for the cartridge last fired (or else the loaded one), falling back to big-bore or frame default.</summary>
        public string CasingTexPath
        {
            get
            {
                if (Frame == null) return null;
                ThingDef activeProj = parent?.TryGetComp<CompPersonalMagazine>()?.FiredProjectile ?? ProjectileOverride;
                if (activeProj != null && Frame.ammunition != null)
                {
                    for (int i = 0; i < Frame.ammunition.Count; i++)
                    {
                        GraphAmmoOption opt = Frame.ammunition[i];
                        if (opt != null && !opt.casingTexPath.NullOrEmpty() && GraphAmmo.ProjectileOf(opt.ammo) == activeProj)
                            return opt.casingTexPath;
                    }
                }
                GraphAmmoOption chosen = Frame.AmmoOption(Ammo);
                if (chosen != null && !chosen.casingTexPath.NullOrEmpty()) return chosen.casingTexPath;
                return IsBigBore && !Frame.bigBoreCasingTexPath.NullOrEmpty() ? Frame.bigBoreCasingTexPath : Frame.casingTexPath;
            }
        }

        /// <summary>Loaded ammunition: the chosen cartridge if the frame lists it and it fits the barrel caliber, else the caliber's default.</summary>
        public ThingDef Ammo
        {
            get
            {
                GraphAmmoOption chosen = Frame?.AmmoOption(ammo);
                if (chosen != null && GraphAmmo.MatchesCaliber(Frame, Assembly, chosen)) return ammo;
                return GraphAmmo.DefaultForCaliber(Frame, Assembly);
            }
        }

        /// <summary>Loads another listed cartridge matching the barrel's caliber; the report and flash follow it.</summary>
        public void SetAmmo(ThingDef next)
        {
            GraphAmmoOption option = Frame?.AmmoOption(next);
            if (option == null || !GraphAmmo.MatchesCaliber(Frame, Assembly, option)) return;
            ammo = next;
            gunshot = null;
            InvalidateStats();
            NotifyChanged();
        }

        /// <summary>
        /// Shell a shotgun's holder puts straight into the chamber by hand, picked in the modding window; null when none
        /// is picked, it is what the magazine holds anyway, or it no longer fits the barrel.
        /// </summary>
        public ThingDef SecondaryAmmo
        {
            get
            {
                GraphAmmoOption chosen = secondaryAmmo == null ? null : Frame?.AmmoOption(secondaryAmmo);
                return chosen != null && secondaryAmmo != Ammo && GraphAmmo.MatchesCaliber(Frame, Assembly, chosen) ? secondaryAmmo : null;
            }
        }

        /// <summary>Picks the secondary shell among the frame's cartridges, or none (null).</summary>
        public void SetSecondaryAmmo(ThingDef next)
        {
            if (next != null)
            {
                GraphAmmoOption option = Frame?.AmmoOption(next);
                if (option == null || !GraphAmmo.MatchesCaliber(Frame, Assembly, option)) return;
            }
            secondaryAmmo = next;
            NotifyChanged();
        }

        /// <summary>Bullet fired by the loaded ammunition, replacing the weapon's default projectile.</summary>
        public ThingDef ProjectileOverride => GraphAmmo.ProjectileOf(Ammo);

        /// <summary>How the support hand holds the rifle as assembled.</summary>
        public GraphGripResult Grip => setupGrip ??= GraphWeaponSetup.EvaluateGrip(Assembly);

        /// <summary>The roles the assembled rifle scores.</summary>
        public GraphRoleResult RoleScores => setupRole ??= GraphWeaponSetup.EvaluateRole(Assembly, Grip);

        /// <summary>The rifle's role: the player's pick among the candidates, or the top score.</summary>
        public GraphWeaponRoleDef Role
        {
            get
            {
                GraphRoleResult scores = RoleScores;
                return roleChoice != null && scores.candidates.Contains(roleChoice) ? roleChoice : scores.role;
            }
        }

        /// <summary>The role the player picked, or null when the rifle follows its top score.</summary>
        public GraphWeaponRoleDef RoleChoice => roleChoice;

        /// <summary>Picks one of the candidate roles; null (or the top role) returns to the top score.</summary>
        public bool SetRoleChoice(GraphWeaponRoleDef choice)
        {
            GraphRoleResult scores = RoleScores;
            if (choice != null && !scores.candidates.Contains(choice)) return false;
            roleChoice = choice == scores.role ? null : choice;
            NotifyChanged();
            return true;
        }

        /// <summary>
        /// Forgets a picked role the current parts no longer offer, and says so when <paramref name="notify"/>.
        /// True when one was dropped.
        /// </summary>
        public bool DropStaleRoleChoice(bool notify = false)
        {
            if (roleChoice == null || RoleScores.candidates.Contains(roleChoice)) return false;
            GraphWeaponRoleDef dropped = roleChoice;
            roleChoice = null;
            if (notify && Current.ProgramState == ProgramState.Playing)
                Messages.Message("HDG_RoleChoiceDropped".Translate(parent.LabelShort, dropped.label, RoleScores.role?.label ?? ""),
                    MessageTypeDefOf.NeutralEvent, false);
            return true;
        }

        // ---- Sharpshooter mode: the role's fire mode ----

        private CompSharpshooterWeapon sharpshooter;
        private bool sharpshooterResolved;
        private GraphWeaponStats stationaryStats;

        public CompSharpshooterWeapon Sharpshooter
        {
            get
            {
                if (!sharpshooterResolved)
                {
                    sharpshooterResolved = true;
                    sharpshooter = parent.GetComp<CompSharpshooterWeapon>();
                }
                return sharpshooter;
            }
        }

        /// <summary>How the sharpshooter mode fires with the rifle's current role.</summary>
        public GraphFireModeDef FireMode => Role?.fireMode;

        /// <summary>The bipod can be set down: one is fitted and the stock gives the hand a place.</summary>
        public bool HasBipodHold => Grip.stationaryStyle != null;

        /// <summary>The sharpshooter mode is on, ready, and the rifle rests on its bipod.</summary>
        public bool Braced => HasBipodHold && FireMode != null && FireMode.PreparationTicks(true) > 0
            && Sharpshooter?.AltModeEffective == true;

        /// <summary>The hold in use now: the bipod hold while braced, else the everyday one.</summary>
        public GraphGripStyleDef ActiveGrip => Braced ? Grip.stationaryStyle : Grip.style;

        /// <summary>Where the support hand is now, on the canvas.</summary>
        public System.Numerics.Vector2? ActiveSupportHand => Braced ? Grip.stationaryHand : Grip.supportHand;

        /// <summary>The firing hand on the pistol grip, on the canvas: across the grip, a third of the way down.</summary>
        public System.Numerics.Vector2? FiringHand
        {
            get
            {
                GraphPartNode grip = Assembly.InSlot("pistol_grip");
                if (grip == null)
                {
                    foreach (GraphPartNode node in Assembly.Supported)
                        if (node.def.firingHand != null) return node.def.firingHand.Value + node.shift;
                    return null;
                }
                if (grip.Layers.Count == 0) return null;
                float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
                foreach (GraphPartLayer layer in grip.Layers)
                {
                    minX = Math.Min(minX, layer.offset.x);
                    minY = Math.Min(minY, layer.offset.y);
                    maxX = Math.Max(maxX, layer.offset.x + layer.size.x);
                    maxY = Math.Max(maxY, layer.offset.y + layer.size.y);
                }
                return new System.Numerics.Vector2((minX + maxX) * 0.5f, minY + (maxY - minY) / 3f) + grip.shift;
            }
        }

        /// <summary>
        /// Where the hands hold the rifle now, in its own plane (x toward the muzzle, y up), cells from where it is drawn:
        /// for mods that draw hands on weapons.
        /// </summary>
        private GraphAnimSample drawnSample;
        private int drawnSampleFrame = -1;

        /// <summary>The clip moment the rifle was last drawn at (null when no clip plays), for the hands drawn after it.</summary>
        public void RecordAnimSample(GraphAnimSample sample)
        {
            drawnSample = sample;
            drawnSampleFrame = RealTime.frameCount;
        }

        /// <summary>The clip moment drawn this frame, if a clip is playing.</summary>
        public GraphAnimSample DrawnAnimSample => drawnSampleFrame == RealTime.frameCount && drawnSample?.def != null ? drawnSample : null;

        /// <summary>
        /// Where the hands hold the rifle, in cells from its draw centre (x toward the muzzle, y up): the firing hand on the
        /// pistol grip and the support hand where the hold puts it. While a reload or other clip plays, a hand the clip moves
        /// follows it (the support hand is left out while the clip has it off the rifle), and the others ride the rifle as
        /// the clip tilts it.
        /// </summary>
        public bool TryGetHands(out System.Numerics.Vector2 firing, out System.Numerics.Vector2? support)
        {
            firing = default;
            support = null;
            if (Frame == null) return false;
            System.Numerics.Vector2? grip = FiringHand;
            if (grip == null) return false;
            System.Numerics.Vector2 firingCanvas = grip.Value;
            System.Numerics.Vector2? supportCanvas = HelodAimHeight.InOneHand((parent.ParentHolder as Pawn_EquipmentTracker)?.pawn) ? null : ActiveSupportHand;
            GraphAnimSample sample = DrawnAnimSample;
            if (sample != null)
            {
                firingCanvas = sample.def.MovesHand(true) && sample.right.visible
                    ? GraphWeaponAnimPose.HandCanvas(sample, this, sample.right)
                    : GraphWeaponAnimPose.WeaponCanvas(sample, this, firingCanvas);
                if (sample.def.MovesHand(false))
                    supportCanvas = sample.left.visible ? GraphWeaponAnimPose.HandCanvas(sample, this, sample.left) : null;
                else if (supportCanvas.HasValue)
                    supportCanvas = GraphWeaponAnimPose.WeaponCanvas(sample, this, supportCanvas.Value);
            }
            firing = GraphWeaponWorldRenderer.CanvasToLocal(this, firingCanvas);
            if (supportCanvas.HasValue) support = GraphWeaponWorldRenderer.CanvasToLocal(this, supportCanvas.Value);
            return true;
        }

        /// <summary>Stats with the bipod hold in place of the everyday one (the everyday stats without a bipod).</summary>
        public GraphWeaponStats StationaryStats
        {
            get
            {
                if (!HasBipodHold) return Stats;
                return stationaryStats ??= Frame == null ? null
                    : GraphWeaponStats.Evaluate(Frame, Assembly, Ammo, Performance, Grip, stationary: true);
            }
        }

        bool ISharpshooterModeSource.HasMode => FireMode != null;

        public int PreparationTicks => FireMode?.PreparationTicks(HasBipodHold) ?? 0;

        public float StatMultiplier(StatDef stat)
        {
            GraphFireModeDef mode = FireMode;
            if (mode == null) return 1f;
            if (stat == StatDefOf.RangedWeapon_WarmupMultiplier) return mode.warmupFactor;
            if (stat == StatDefOf.RangedWeapon_RangeMultiplier) return mode.rangeFactor;
            if (stat != StatDefOf.RangedWeapon_Cooldown) return 1f;
            float factor = mode.cooldownFactor;
            if (HasBipodHold && mode.PreparationTicks(true) > 0 && Stats != null && StationaryStats != null)
                factor *= StationaryStats.CooldownFactor / System.Math.Max(0.0001f, Stats.CooldownFactor);
            return factor;
        }

        public float AccuracyMultiplier
        {
            get
            {
                GraphFireModeDef mode = FireMode;
                if (mode == null) return 1f;
                float factor = mode.AccuracyFactor(HasBipodHold);
                if (HasBipodHold && mode.PreparationTicks(true) > 0 && Stats != null && StationaryStats != null)
                    factor *= StationaryStats.AccuracyMediumFactor / System.Math.Max(0.0001f, Stats.AccuracyMediumFactor);
                return factor;
            }
        }

        public bool DefensiveAI => FireMode?.DefensiveAI == true;

        /// <summary>Only a mode that waits for the shooter to settle is shot from a rest: suppressive bursts without a bipod are not.</summary>
        public bool UsesSupportedFire => FireMode?.supportedFire == true && PreparationTicks > 0;

        public string ModeLabel => FireMode?.LabelCap ?? "";

        public string ModeDescription
        {
            get
            {
                GraphFireModeDef mode = FireMode;
                if (mode == null) return "";
                return mode.description + "\n\n" + "HDG_FireMode_Numbers".Translate(Role.LabelCap,
                    ModeBurstShots(Stats?.BurstShots ?? 1).ToString(), mode.warmupFactor.ToStringPercent(),
                    mode.cooldownFactor.ToStringPercent(), mode.rangeFactor.ToStringPercent(), AccuracyMultiplier.ToStringPercent());
            }
        }

        /// <summary>The role's mode is on and ready to fire. A gun with a mode verb of its own does not use the role's.</summary>
        public bool ModeEffective => FireMode != null && Sharpshooter?.Source == this && Sharpshooter.AltModeEffective;

        /// <summary>Shots per pull: the mode's burst when it is effective, else the trigger group's.</summary>
        public int ModeBurstShots(int burst) => ModeEffective ? FireMode.BurstShots(burst) : burst;

        public int ModeBurstInterval(int ticks)
            => ModeEffective && ticks > 0 ? System.Math.Max(1, (int)System.Math.Round(ticks * FireMode.burstIntervalFactor)) : ticks;

        public GraphWeaponPerformance Performance
            => performance ??= Frame == null ? null : GraphWeaponPerformance.Evaluate(Frame, Assembly, gasSetting);

        private GraphWeaponStats stats;
        private readonly Dictionary<StatDef, float> statOffsets = new Dictionary<StatDef, float>();
        private readonly Dictionary<StatDef, float> statFactors = new Dictionary<StatDef, float>();

        /// <summary>Combat stats the installed parts, gas setting and cartridge give the rifle.</summary>
        public GraphWeaponStats Stats
        {
            get
            {
                if (stats == null && Frame != null)
                {
                    stats = GraphWeaponStats.Evaluate(Frame, Assembly, Ammo, Performance, Grip);
                    statOffsets.Clear();
                    statFactors.Clear();
                    stats.Apply(statOffsets, statFactors, parent.def);
                }
                return stats;
            }
        }

        private void InvalidateStats()
        {
            stats = null;
            stationaryStats = null;
            foreach (StatDef stat in statOffsets.Keys) stat.Worker?.ClearCacheForThing(parent);
            foreach (StatDef stat in statFactors.Keys) stat.Worker?.ClearCacheForThing(parent);
        }

        public override float GetStatOffset(StatDef stat)
            => Stats != null && statOffsets.TryGetValue(stat, out float value) ? value : 0f;

        public override float GetStatFactor(StatDef stat)
            => Stats != null && statFactors.TryGetValue(stat, out float value) ? value : 1f;

        /// <summary>
        /// Rounds left in the magazine, drawn in its stack (and seen through a magazine window) when the rifle is drawn. The base game
        /// keeps no magazine count, so this stays null (a full magazine) until personal reloading sets it.
        /// </summary>
        public int? MagazineRounds { get; set; }

        /// <summary>Personal reloading counts a round in the chamber besides <see cref="MagazineRounds"/>.</summary>
        public bool ChamberLoaded { get; set; }

        /// <summary>
        /// Set by an integration that owns weapon ammunition: reads the magazine of a graph rifle it manages, or returns null to
        /// leave the rifle to <see cref="MagazineRounds"/>. Asked whenever the magazine is drawn, so it always shows the current count.
        /// </summary>
        public static Func<CompGraphModularWeapon, GraphMagazineReading?> ExternalMagazine;

        /// <summary>Raised after parts, gas setting or loaded ammunition change (not on load), for integrations that mirror them.</summary>
        public static event Action<CompGraphModularWeapon> Changed;

        private void NotifyChanged() => Changed?.Invoke(this);

        private GraphMagazineReading? ExternalReading => ExternalMagazine?.Invoke(this);

        /// <summary>Rounds in the rifle, the chambered one included, when an integration or personal reloading keeps count, else null.</summary>
        public int? LoadedRounds => ExternalReading?.rounds ?? (ChamberLoaded ? MagazineRounds + 1 : MagazineRounds);

        private readonly GraphWeaponBoltHold boltHold = new GraphWeaponBoltHold();

        /// <summary>Bolt hold-open after the last round (see <see cref="GraphWeaponBoltHold"/>).</summary>
        public GraphWeaponBoltHold BoltHold
        {
            get
            {
                boltHold.Update(this);
                return boltHold;
            }
        }

        /// <summary>Rounds to draw in the inserted magazine: the integration's count, <see cref="MagazineRounds"/>, or a full magazine.</summary>
        public int MagazineRoundsShown(GraphWeaponPartDef magazine)
        {
            int cap = magazine?.CapacityFor(IsBigBore) ?? 0;
            return System.Math.Max(0, System.Math.Min(cap, ExternalReading?.rounds ?? MagazineRounds ?? cap));
        }

        /// <summary>Ammunition the magazine's rounds are drawn as: the integration's loaded round if the frame lists it, else <see cref="Ammo"/>.</summary>
        public ThingDef MagazineAmmoShown
        {
            get
            {
                ThingDef shown = ExternalReading?.ammo;
                return shown != null && Frame?.AmmoOption(shown) != null ? shown : Ammo;
            }
        }

        public void SetParts(List<GraphWeaponPartDef> next, Dictionary<string, int> nextSteps = null)
        {
            parts = next ?? new List<GraphWeaponPartDef>();
            if (nextSteps != null)
            {
                partSteps = new Dictionary<string, int>(nextSteps);
            }
            else
            {
                var activeKeys = new HashSet<string>();
                foreach (GraphWeaponPartDef p in parts)
                    if (p != null) activeKeys.Add(p.NodeKey);
                var pruned = new Dictionary<string, int>();
                foreach (KeyValuePair<string, int> kv in partSteps)
                    if (activeKeys.Contains(GraphWeaponPartDef.StepOwner(kv.Key))) pruned[kv.Key] = kv.Value;
                partSteps = pruned;
            }
            assembly = null;
            setupGrip = null;
            setupRole = null;
            performance = null;
            gunshot = null;
            launcherResolved = false;
            // Without an adjustable gas block the port passes its fixed amount again.
            if (!GasAdjustable) gasSetting = 1f;
            if (Frame != null && ammo != null && !GraphAmmo.MatchesCaliber(Frame, Assembly, Frame.AmmoOption(ammo)))
                ammo = GraphAmmo.DefaultForCaliber(Frame, Assembly);
            InvalidateStats();
            DropStaleRoleChoice(true);
            // A rifle lying on the map is printed into the section mesh; reprint its new parts.
            if (parent.Spawned) parent.DirtyMapMesh(parent.Map);
            NotifyChanged();
        }

        /// <summary>Moves the part under <paramref name="key"/> (a slot, or a rail-mounted part's name) to a discrete rail/stock-tube step. Returns false if out of bounds or blocked.</summary>
        public bool TrySetPartStep(string key, int targetStep, out GraphPartNode blocker)
        {
            blocker = null;
            if (key.NullOrEmpty()) return false;
            GraphWeaponAssembly current = Assembly;
            GraphPartNode node = current.InSlot(key);
            if (node == null || !current.CanMoveToStep(node, targetStep, out blocker)) return false;
            if (node.step == targetStep) return true;
            var updated = new Dictionary<string, int>(partSteps);
            if (targetStep == node.DefaultStep) updated.Remove(key);
            else updated[key] = targetStep;
            // The step counts along the rail the part is on: keep that rail even if it only went there for room.
            if (node.railIndex != 0) updated[GraphWeaponPartDef.RailChoiceKey(key)] = node.railIndex;
            ApplySteps(updated);
            return true;
        }

        /// <summary>
        /// The rails the part under <paramref name="key"/> can clamp to on this rifle: by its link's rail index, and through
        /// its versions drawn for other rails. A version already fitted elsewhere on the rifle is left out.
        /// </summary>
        public List<GraphRailOption> RailOptions(string key)
        {
            var result = new List<GraphRailOption>();
            GraphWeaponAssembly current = Assembly;
            GraphPartNode node = current.InSlot(key);
            if (node?.PositionLink == null || !node.PositionLink.link.RailMount) return result;
            var seen = new HashSet<(GraphWeaponPartDef, int)>();
            foreach (GraphWeaponPartDef version in node.def.RailGroup)
            {
                if (version != node.def && parts.Contains(version)) continue;
                GraphPartLink link = version.PositionLink;
                if (link == null || !link.RailMount) continue;
                foreach (GraphPartNode provider in current.Supported)
                {
                    if (provider == node) continue;
                    foreach (GraphSocket socket in provider.def.sockets)
                    {
                        int index = link.RailIndex(socket.type);
                        if (index < 0 || !socket.IsRail || !seen.Add((version, index))) continue;
                        result.Add(new GraphRailOption
                        {
                            def = version,
                            railIndex = index,
                            state = new GraphLinkState { link = link, provider = provider, socket = socket, carried = current.CarriedBody(version) },
                        });
                    }
                }
            }
            result.Sort((a, b) =>
            {
                int byFace = GraphRailMap.FaceOrder(a.Track).CompareTo(GraphRailMap.FaceOrder(b.Track));
                return byFace != 0 ? byFace : a.RearX.CompareTo(b.RearX);
            });
            return result;
        }

        /// <summary>The option among <see cref="RailOptions"/> the part under <paramref name="key"/> sits on now.</summary>
        public static bool IsCurrentRail(GraphPartNode node, GraphRailOption option)
            => node != null && option.def == node.def && option.railIndex == node.railIndex;

        /// <summary>
        /// The rifle's parts and steps with the part under <paramref name="key"/> moved onto <paramref name="option"/>'s rail,
        /// at <paramref name="step"/> when given (else wherever it has room). False when it does not land there.
        /// </summary>
        public bool PlanRailMove(string key, GraphRailOption option, int? step,
            out List<GraphWeaponPartDef> nextParts, out Dictionary<string, int> nextSteps)
        {
            nextParts = null;
            nextSteps = null;
            GraphPartNode node = Assembly.InSlot(key);
            if (node == null || option == null) return false;
            string nextKey = option.def.NodeKey;
            nextParts = parts;
            if (option.def != node.def)
            {
                if (parts.Contains(option.def)) return false;
                nextParts = new List<GraphWeaponPartDef>(parts);
                nextParts[nextParts.IndexOf(node.def)] = option.def;
            }
            nextSteps = new Dictionary<string, int>(partSteps);
            nextSteps.Remove(key);
            nextSteps.Remove(GraphWeaponPartDef.RailChoiceKey(key));
            if (option.railIndex != 0) nextSteps[GraphWeaponPartDef.RailChoiceKey(nextKey)] = option.railIndex;
            if (step.HasValue) nextSteps[nextKey] = step.Value;
            GraphPartNode moved = GraphWeaponAssembly.Solve(nextParts, nextSteps).InSlot(nextKey);
            if (moved == null || moved.def != option.def || moved.railIndex != option.railIndex
                || moved.PositionLink?.socket.railTrack != option.Track) return false;
            if (step.HasValue && moved.step != step.Value) return false;
            if (moved.step == moved.DefaultStep) nextSteps.Remove(nextKey);
            else nextSteps[nextKey] = moved.step;
            return true;
        }

        /// <summary>
        /// Moves the part under <paramref name="key"/> onto <paramref name="option"/>'s rail (swapping in its version drawn
        /// for that rail), at <paramref name="step"/> when given. Returns false when it does not fit there.
        /// </summary>
        public bool TryMoveToRail(string key, GraphRailOption option, int? step = null)
        {
            GraphPartNode node = Assembly.InSlot(key);
            if (IsCurrentRail(node, option))
                return !step.HasValue || TrySetPartStep(key, step.Value, out _);
            if (!PlanRailMove(key, option, step, out List<GraphWeaponPartDef> nextParts, out Dictionary<string, int> nextSteps))
                return false;
            if (nextParts != parts) SetParts(nextParts, nextSteps);
            else ApplySteps(nextSteps);
            return true;
        }

        private void ApplySteps(Dictionary<string, int> updated)
        {
            partSteps = updated;
            assembly = null;
            setupGrip = null;
            setupRole = null;
            performance = null;
            gunshot = null;
            InvalidateStats();
            DropStaleRoleChoice(true);
            if (parent.Spawned) parent.DirtyMapMesh(parent.Map);
            NotifyChanged();
        }

        private readonly GraphThermalState thermal = new GraphThermalState();
        private GraphThermalGeometry thermalGeometry;
        private int printedSurface;

        /// <summary>Barrel heat and rime brought up to the current tick.</summary>
        public GraphThermalState Thermal
        {
            get
            {
                thermal.Update(this);
                return thermal;
            }
        }

        /// <summary>The barrel and handguard span, muzzle and gas block on the canvas, for placing haze and wisps.</summary>
        public GraphThermalGeometry ThermalGeometry
        {
            get
            {
                if (thermalGeometry == null || thermalGeometry.assembly != Assembly) thermalGeometry = GraphThermalGeometry.Build(Assembly);
                return thermalGeometry;
            }
        }

        /// <summary>
        /// Notes the frost and water a lying rifle was printed with (see <see cref="ThermalTickRare"/>). While a film is still
        /// being painted the print is not <paramref name="complete"/>, and the next update repeats it.
        /// </summary>
        public void MarkSurfacePrinted(bool complete) => printedSurface = complete ? thermal.SurfaceSignature : -1;

        /// <summary>Occasional update for a rifle lying on the map: reprints its mesh when the rime or water changed visibly.</summary>
        public void ThermalTickRare()
        {
            thermal.Update(this);
            if (thermal.SurfaceSignature != printedSurface && parent.Spawned)
            {
                printedSurface = thermal.SurfaceSignature;
                parent.DirtyMapMesh(parent.Map);
            }
        }

        private GraphAimPose lastAim = new GraphAimPose { frame = -1000 };
        private Pawn lastShooter;

        /// <summary>Records where the equipped rifle was drawn, for placing shot effects.</summary>
        public void RecordAim(GraphAimPose pose) => lastAim = pose;

        /// <summary>The rifle was drawn in its holder's hands this frame.</summary>
        public bool DrawnInHands => lastAim.frame == Waylith.Time.FrameCount;

        /// <summary>One successful shot: cycles the moving parts and starts muzzle and casing effects.</summary>
        public void NotifyShot(Verb verb)
        {
            lastShotTick = Find.TickManager.TicksGame;
            boltHold.Shot();
            thermal.AddShot(this);
            GraphWeaponPerformance stats = Performance;
            if (stats != null && !stats.SelfLoading)
            {
                // A manual action is worked by hand before the next shot, within the time the gun takes between shots.
                float? between = parent.TryGetComp<CompPersonalMagazine>()?.TrackedCooldownSeconds(false);
                GraphWeaponAnimPlayer.Play(this, GraphAnimKind.Cycle, seconds: between > 0f ? between.Value * 0.9f : 0f);
            }
            Pawn shooter = verb.CasterPawn;
            lastShooter = shooter;
            Map map = shooter?.MapHeld;
            if (map == null) return;
            GraphAimPose pose = lastAim;
            if (Waylith.Time.FrameCount - pose.frame > 30)
            {
                // Not drawn recently (off screen): aim from the pawn toward the target.
                float aimAngle = verb.CurrentTarget.IsValid
                    ? (verb.CurrentTarget.CenterVector3 - shooter.DrawPos).AngleFlat() : shooter.Rotation.AsAngle;
                pose = GraphWeaponWorldRenderer.AimPose(parent, shooter.DrawPos.ToNative(), aimAngle);
            }
            if (verb is Verb_ShootM79)
            {
                // The verb plays the 40mm report itself, and the case stays in until the reload.
                GraphLauncherFx.Shot(this, map, pose, Assembly.MuzzlePoint);
                return;
            }
            map.GetComponent<MapComponent_GraphWeaponEffects>()?.Shot(this, pose);
            GraphGunshotAudio.PlayShot(GunshotSettings, GunshotKey, SoundInfo.InMap(new TargetInfo(shooter.Position, map)));
            // The bullet's crack, heard where its path passes the listener.
            System.Numerics.Vector2? muzzlePoint = Assembly.MuzzlePoint;
            System.Numerics.Vector3 muzzle = muzzlePoint != null
                ? GraphWeaponWorldRenderer.CanvasToWorld(this, muzzlePoint.Value, pose) : shooter.DrawPos.ToNative();
            if (verb.CurrentTarget.IsValid)
                GraphBulletCrack.PlayAlong(GunshotSettings, muzzle, verb.CurrentTarget.CenterVector3.ToNative(), map);
        }

        /// <summary>A manual action threw out the fired case (or an unfired live round when <paramref name="liveRound"/> is true).</summary>
        public void NotifyEject(Pawn pawn, bool liveRound = false)
        {
            Map map = pawn?.MapHeld;
            if (map == null) return;
            GraphAimPose pose = lastAim;
            if (Waylith.Time.FrameCount - pose.frame > 30)
                pose = GraphWeaponWorldRenderer.AimPose(parent, pawn.DrawPos.ToNative(), pawn.Rotation.AsAngle);
            map.GetComponent<MapComponent_GraphWeaponEffects>()?.EjectCase(this, pose, liveRound);
        }

        /// <summary>The last round of an en-bloc clip rifle was fired: eject the empty clip upward and play the metallic ping.</summary>
        public void NotifyClipEject()
        {
            Pawn pawn = lastShooter ?? (parent.ParentHolder as Pawn_EquipmentTracker)?.pawn;
            Map map = pawn?.MapHeld;
            if (map == null) return;
            GraphAimPose pose = lastAim;
            if (Waylith.Time.FrameCount - pose.frame > 30)
                pose = GraphWeaponWorldRenderer.AimPose(parent, pawn.DrawPos.ToNative(), pawn.Rotation.AsAngle);
            map.GetComponent<MapComponent_GraphWeaponEffects>()?.EjectClip(this, pose);
            GraphGarandPingAudio.Play(SoundInfo.InMap(new TargetInfo(pawn.Position, map)));
        }

        /// <summary>An empty stripper clip was knocked clear after loading (e.g. M1903 bolt closed over the bridge).</summary>
        public void NotifyStripperClipEject(Pawn pawn)
        {
            Map map = pawn?.MapHeld;
            if (map == null) return;
            GraphAimPose pose = lastAim;
            if (Waylith.Time.FrameCount - pose.frame > 30)
                pose = GraphWeaponWorldRenderer.AimPose(parent, pawn.DrawPos.ToNative(), pawn.Rotation.AsAngle);
            map.GetComponent<MapComponent_GraphWeaponEffects>()?.EjectClip(this, pose);
        }

        /// <summary>One grenade shot of the underbarrel launcher: its own flash and smoke at the launcher muzzle; the rifle does not cycle or report.</summary>
        public void NotifyLauncherShot(Verb verb)
        {
            Pawn shooter = verb.CasterPawn;
            lastShooter = shooter;
            Map map = shooter?.MapHeld;
            if (map == null) return;
            GraphAimPose pose = lastAim;
            if (Waylith.Time.FrameCount - pose.frame > 30)
            {
                float aimAngle = verb.CurrentTarget.IsValid
                    ? (verb.CurrentTarget.CenterVector3 - shooter.DrawPos).AngleFlat() : shooter.Rotation.AsAngle;
                pose = GraphWeaponWorldRenderer.AimPose(parent, shooter.DrawPos.ToNative(), aimAngle);
            }
            GraphLauncherFx.Shot(this, map, pose);
        }

        /// <summary>The open breech of the underbarrel launcher in the world (where its empty case falls out), or null without one.</summary>
        public System.Numerics.Vector3? LauncherBreechWorld(Pawn pawn)
        {
            if (pawn?.MapHeld == null) return null;
            foreach (GraphPartNode node in Assembly.Supported)
            {
                if (node.def.launcher == null || node.def.launcherRound == null) continue;
                GraphPoint size = node.def.launcherRounds.Count > 0 ? node.def.launcherRounds[0].size : null;
                System.Numerics.Vector2 breech = node.def.launcherRound.Value + node.shift
                    + new System.Numerics.Vector2(size == null ? 0f : size.Value.X * 0.3f, size == null ? 0f : size.Value.Y * 0.5f);
                GraphAimPose pose = lastAim;
                if (Waylith.Time.FrameCount - pose.frame > 30)
                    pose = GraphWeaponWorldRenderer.AimPose(parent, pawn.DrawPos.ToNative(), pawn.Rotation.AsAngle);
                return GraphWeaponWorldRenderer.CanvasToWorld(this, breech, pose);
            }
            return null;
        }

        private const int SightTurnTicks = 20, SightHoldTicks = 300;
        private float sightRaise;
        private int sightTick = -1, sightAimTick = -SightHoldTicks - 1;

        /// <summary>
        /// How far a folding sight stands up now, 0..1: it rises as the wielder starts to aim this weapon, stays up through the
        /// cooldown and a reload, and folds a while after the last aim. Asked for each time the weapon is drawn in the hands.
        /// </summary>
        public float SightRaise()
        {
            int now = Find.TickManager.TicksGame;
            Pawn pawn = (parent.ParentHolder as Pawn_EquipmentTracker)?.pawn;
            if (pawn?.stances?.curStance is Stance_Busy busy && busy.verb?.EquipmentSource == parent) sightAimTick = now;
            float target = pawn != null && now - sightAimTick <= SightHoldTicks ? 1f : 0f;
            // Out of sight for long: it was folded meanwhile, and rises from there.
            if (sightTick < 0 || now - sightTick > SightHoldTicks) { sightRaise = 0f; sightTick = now; }
            float step = (now - sightTick) / (float)SightTurnTicks;
            sightTick = now;
            sightRaise = target > sightRaise ? Math.Min(target, sightRaise + step) : Math.Max(target, sightRaise - step);
            return sightRaise;
        }

        private const int BipodTurnTicks = 24;
        private float bipodDown;
        private int bipodTick = -1;

        /// <summary>The wielder stands still in a mode that rests the rifle on its bipod: getting ready, or ready (<see cref="Braced"/>).</summary>
        public bool SetOnBipod => HasBipodHold && FireMode != null && FireMode.PreparationTicks(true) > 0 && Sharpshooter is CompSharpshooterWeapon mode
            && mode.altModeActive && mode.CanUseSharpshooterMode && (mode.ReadyToFire || mode.Preparation.StartedAt >= 0);

        /// <summary>How far the bipod's legs are unfolded now, 0..1. Asked for each time the weapon is drawn in the hands.</summary>
        public float BipodDown()
        {
            int now = Find.TickManager.TicksGame;
            float target = SetOnBipod ? 1f : 0f;
            // Not drawn for a while: whatever the legs did meanwhile is done.
            float step = bipodTick < 0 ? 1f : (now - bipodTick) / (float)BipodTurnTicks;
            bipodTick = now;
            bipodDown = target > bipodDown ? Math.Min(target, bipodDown + step) : Math.Max(target, bipodDown - step);
            return bipodDown;
        }

        /// <summary>Moving-part pose for the equipped rifle, following the last shot.</summary>
        public GraphWeaponPose CurrentPose()
        {
            float gripped = parent?.ParentHolder is Pawn_EquipmentTracker ? 1f : 0f;
            GraphWeaponPerformance stats = Performance;
            if (stats == null || !stats.SelfLoading || stats.RoundsPerMinute <= 0f)
                return new GraphWeaponPose { gripSafety = gripped };
            float cycleTicks = 3600f / stats.RoundsPerMinute;
            float t = (Find.TickManager.TicksGame - lastShotTick) / cycleTicks;
            if (stats.OpenBolt)
            {
                Pawn pawn = (parent.ParentHolder as Pawn_EquipmentTracker)?.pawn;
                bool cocked = pawn != null && pawn.Drafted && (LoadedRounds == null || LoadedRounds > 0) && !BoltHold.HeldOpen;
                GraphWeaponPose openPose = GraphWeaponPose.OpenBoltCycle(t, cocked);
                openPose.gripSafety = gripped;
                return openPose;
            }
            GraphWeaponPose pose = GraphWeaponPose.Cycle(t);
            pose.gripSafety = gripped;
            if (BoltHold.HeldOpen)
            {
                // The last shot: the carrier comes forward only as far as the bolt catch and the hammer stays cocked.
                pose.carrierTravel = t >= 0f && t < 1f ? GraphWeaponAnimator.HoldOpenAt(t) : GraphWeaponAnimator.HoldOpenTravel;
                if (t < 0f || t >= 1f) pose.hammerAngle = 0f;
            }
            return pose;
        }

        public void ResetToFactory()
        {
            partSteps = new Dictionary<string, int>();
            SetParts(Frame == null ? null : GraphWeaponAssembly.Prune(new List<GraphWeaponPartDef>(Frame.defaultParts), out _), new Dictionary<string, int>());
            GasSetting = 1f;
        }

        public override void PostPostMake()
        {
            base.PostPostMake();
            ResetToFactory();
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Collections.Look(ref parts, "graphParts", LookMode.Def);
            Scribe_Collections.Look(ref partSteps, "graphPartSteps", LookMode.Value, LookMode.Value);
            Scribe_Values.Look(ref gasSetting, "graphGasSetting", 1f);
            Scribe_Defs.Look(ref ammo, "graphAmmo");
            Scribe_Defs.Look(ref secondaryAmmo, "graphSecondaryAmmo");
            Scribe_Defs.Look(ref roleChoice, "graphRoleChoice");
            Scribe_Deep.Look(ref launcherThing, "graphLauncher");
            boltHold.Expose(this);
            thermal.Expose();
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                launcherResolved = false;
                parts ??= new List<GraphWeaponPartDef>();
                parts.RemoveAll(part => part == null);
                partSteps ??= new Dictionary<string, int>();
                assembly = null;
                setupGrip = null;
                setupRole = null;
                performance = null;
                gunshot = null;
                if (!GasAdjustable) gasSetting = 1f;
                InvalidateStats();
                DropStaleRoleChoice();
            }
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetGizmosExtra()) yield return gizmo;
            // Normal modification goes through the weapon bench (CompModularWeaponWorkbench);
            // this shortcut skips the bench for development only.
            if (Frame == null || !Frame.moddable || !Prefs.DevMode) yield break;
            yield return new Command_Action
            {
                defaultLabel = "DEV: " + "HDG_Command_Modding".Translate(),
                defaultDesc = "HDG_Command_ModdingDesc".Translate(),
                icon = parent.def.uiIcon,
                action = () => Find.WindowStack.Add(new Dialog_GraphModularWeapon(this))
            };
        }

        public override string CompInspectStringExtra()
        {
            GraphWeaponPerformance stats = Performance;
            if (stats == null) return null;
            if (!stats.CanFire)
                return (stats.CaliberMismatch ? "HDG_Inspect_CaliberMismatch".Translate() : "HDG_Inspect_CannotFire".Translate());
            string text = stats.HasFault
                ? "HDG_Inspect_Reliability".Translate(stats.RoundsPerStoppage.ToString("0")).ToString()
                : "";
            GraphThermalState state = Thermal;
            string extra = null;
            if (state.heat >= 40f) extra = "HDG_Inspect_BarrelHot".Translate(state.BarrelCelsius.ToString("0")).ToString();
            else if (state.frost[0] > 0.3f || state.frost[2] > 0.3f) extra = "HDG_Inspect_Rime".Translate().ToString();
            else if (state.wetBody > 0.3f) extra = "HDG_Inspect_Wet".Translate().ToString();
            if (extra != null) text = text.Length > 0 ? text + "\n" + extra : extra;
            return text.Length > 0 ? text : null;
        }
    }
}
