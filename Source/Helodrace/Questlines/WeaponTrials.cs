using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.QuestGen;
using Verse;

namespace Helodrace.Questlines
{
    public enum WeaponTrialTarget
    {
        Any,
        Humanlike,
        Mechanoid
    }

    /// <summary>One counted goal of a weapon trial. Written in the quest root's XML and copied into the running quest.</summary>
    public sealed class WeaponTrialObjective : IExposable
    {
        [MustTranslate] public string label;
        /// <summary>The weapon as damage names it: a gun, a grenade item, or a mounted gun's building and turret gun.</summary>
        public List<ThingDef> weapons = new List<ThingDef>();
        /// <summary>For trials by cartridge. Decides alone when the projectile is known; otherwise <see cref="weapons"/> does.</summary>
        public List<ThingDef> projectiles = new List<ThingDef>();
        public WeaponTrialTarget target;
        /// <summary>Only hits from farther than this count; negative for no limit.</summary>
        public float beyondDistance = -1f;
        /// <summary>Only hits from this distance or closer count; negative for no limit.</summary>
        public float withinDistance = -1f;
        /// <summary>Count serious harm (see <see cref="WeaponTrialHarm"/>) instead of kills.</summary>
        public bool seriousHarm;
        public int count = 1;

        // Pawns already counted, so that none counts twice.
        private List<int> counted = new List<int>();

        public int Done => Math.Min(count, counted.Count);
        public bool Complete => counted.Count >= count;

        public WeaponTrialObjective Copy() => new WeaponTrialObjective
        {
            label = label, weapons = weapons.ToList(), projectiles = projectiles.ToList(), target = target,
            beyondDistance = beyondDistance, withinDistance = withinDistance, seriousHarm = seriousHarm, count = count,
        };

        public bool Matches(Pawn victim, ThingDef weapon, ThingDef projectile, float distance)
        {
            bool armed = projectiles.Count > 0 && projectile != null ? projectiles.Contains(projectile) : weapons.Contains(weapon);
            return armed
                && (beyondDistance < 0f || distance > beyondDistance)
                && (withinDistance < 0f || distance <= withinDistance)
                && target switch
                {
                    WeaponTrialTarget.Humanlike => victim.RaceProps.Humanlike,
                    WeaponTrialTarget.Mechanoid => victim.RaceProps.IsMechanoid,
                    _ => true
                };
        }

        public bool Count(Pawn victim)
        {
            if (Complete || counted.Contains(victim.thingIDNumber))
            {
                return false;
            }

            counted.Add(victim.thingIDNumber);
            return true;
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref label, "label");
            Scribe_Collections.Look(ref weapons, "weapons", LookMode.Def);
            Scribe_Collections.Look(ref projectiles, "projectiles", LookMode.Def);
            Scribe_Values.Look(ref target, "target");
            Scribe_Values.Look(ref beyondDistance, "beyondDistance", -1f);
            Scribe_Values.Look(ref withinDistance, "withinDistance", -1f);
            Scribe_Values.Look(ref seriousHarm, "seriousHarm");
            Scribe_Values.Look(ref count, "count", 1);
            Scribe_Collections.Look(ref counted, "counted", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                weapons ??= new List<ThingDef>();
                projectiles ??= new List<ThingDef>();
                counted ??= new List<int>();
            }
        }
    }

    /// <summary>
    /// A field trial of Whitmore Arms: accepting it sends for the test equipment, and it succeeds when every objective is
    /// met. It has no deadline; it stops while the weapon is lost or the ammunition is used up (see <see cref="WeaponTrialResupply"/>).
    /// </summary>
    public sealed class QuestNode_Root_WeaponTrial : QuestNode
    {
        public List<ThingDefCountClass> equipment = new List<ThingDefCountClass>();
        public List<ThingDefCountClass> ammunition = new List<ThingDefCountClass>();
        public List<WeaponTrialObjective> objectives = new List<WeaponTrialObjective>();
        public int rewardSilver;
        public float rewardTrust;
        public List<ThingDefCountClass> rewardItems = new List<ThingDefCountClass>();
        /// <summary>How to use the issued equipment, shown below the record.</summary>
        [MustTranslate] public string usage;

        protected override bool TestRunInt(Slate slate) => Find.AnyPlayerHomeMap != null;

        protected override void RunInt()
        {
            Quest quest = QuestGen.quest;
            Slate slate = QuestGen.slate;
            string accepted = slate.Get<string>("inSignal");
            string completed = QuestGen.GenerateNewSignal("WeaponTrialCompleted");
            quest.AddPart(new QuestPart_IssueThings
            {
                inSignal = accepted, things = equipment.Concat(ammunition).ToList(), mapParent = (slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap)?.Parent,
            });
            quest.AddPart(new QuestPart_WeaponTrial
            {
                inSignalEnable = accepted, outSignal = completed, objectives = objectives.Select(o => o.Copy()).ToList(),
                equipment = equipment.ToList(), ammunition = ammunition.ToList(),
                rewardSilver = rewardSilver, rewardTrust = rewardTrust, rewardItems = rewardItems.ToList(), usage = usage,
            });
            quest.End(QuestEndOutcome.Success, inSignal: completed, sendStandardLetter: true);
        }
    }

    public sealed class QuestPart_WeaponTrial : QuestPartActivable, IQuestBriefSource, IForceCompletable
    {
        public string outSignal;
        public List<WeaponTrialObjective> objectives = new List<WeaponTrialObjective>();
        public int rewardSilver;
        public float rewardTrust;
        public List<ThingDefCountClass> rewardItems = new List<ThingDefCountClass>();
        public string usage;
        public List<ThingDefCountClass> equipment = new List<ThingDefCountClass>();
        public List<ThingDefCountClass> ammunition = new List<ThingDefCountClass>();

        private const int SupplyCheckInterval = 600;
        private bool weaponLost, ammunitionGone, reported;
        private int missedChecks;

        public bool WeaponLost => weaponLost;
        public bool AmmunitionGone => ammunitionGone;
        public bool Stopped => State == QuestPartState.Enabled && (weaponLost || ammunitionGone);

        public string MissingText => string.Join("\n", new[]
        {
            weaponLost ? "HD_WeaponTrial_WeaponLost".Translate().Resolve() : null,
            ammunitionGone ? "HD_WeaponTrial_AmmunitionGone".Translate().Resolve() : null,
        }.Where(t => t != null));

        public void Recheck()
        {
            List<ThingDef> weapons = objectives.SelectMany(o => o.weapons).Concat(equipment.Select(e => e.thingDef)).Distinct().ToList();
            weaponLost = equipment.Count > 0 && !WeaponTrialResupply.AnyHeld(weapons);
            ammunitionGone = ammunition.Count > 0 && !WeaponTrialResupply.AnyAmmunition(ammunition.Select(a => a.thingDef).ToList(), weapons);
        }

        public override void QuestPartTick()
        {
            base.QuestPartTick();
            if (Find.TickManager.TicksGame % SupplyCheckInterval != 0)
            {
                return;
            }

            Recheck();
            if (!Stopped)
            {
                missedChecks = 0;
                reported = false;
                return;
            }

            // The last grenade or round may still be in the air at the first check.
            if (++missedChecks >= 2 && !reported)
            {
                reported = true;
                ChoiceLetter letter = LetterMaker.MakeLetter("HD_WeaponTrial_StoppedLabel".Translate(quest.name),
                    WeaponTrialResupply.Text(this), DefDatabase<LetterDef>.GetNamed("HD_WeaponTrialStopped"), GameComponent_HighContact.LowFaction, quest);
                letter.title = letter.Label;
                Find.LetterStack.ReceiveLetter(letter);
            }
        }

        public override string DescriptionPart => Brief.Format();

        public QuestBrief Brief => new QuestBrief
        {
            Client = "HD_StrawBoss".Translate().Resolve(),
            Goals = (Stopped ? "HD_WeaponTrial_StoppedNote".Translate().Resolve() + "\n" + MissingText + "\n" : string.Empty)
                + string.Join("\n", objectives.Select(o => "HD_WeaponTrial_ProgressLine".Translate(o.label, o.Done, o.count).Resolve())),
            Notes = (objectives.Any(o => o.seriousHarm) ? "HD_WeaponTrial_SeriousHarm".Translate(WeaponTrialHarm.HealthShare.ToStringPercent()).Resolve() + "\n" : string.Empty)
                + "HD_WeaponTrial_Rules".Translate().Resolve() + "\n" + usage,
            Rewards = "HD_WeaponTrial_Reward".Translate(rewardSilver.ToString("N0"), rewardTrust.ToString("0.#")).Resolve()
                + (rewardItems != null && rewardItems.Count > 0
                    ? "\n" + string.Join("\n", rewardItems.Where(r => r?.thingDef != null && r.count > 0).Select(r => $"{r.thingDef.LabelCap} x{r.count}"))
                    : string.Empty),
        };

        protected override void Enable(SignalArgs receivedArgs)
        {
            base.Enable(receivedArgs);
            WeaponTrials.Refresh();
        }

        public override void Cleanup()
        {
            base.Cleanup();
            WeaponTrials.Refresh();
        }

        public void Record(WeaponTrialObjective objective, Pawn victim)
        {
            if (State != QuestPartState.Enabled || !objective.Count(victim))
            {
                return;
            }

            Messages.Message("HD_WeaponTrial_ProgressLine".Translate(objective.label, objective.Done, objective.count),
                new LookTargets(victim), MessageTypeDefOf.PositiveEvent, false);
            if (objectives.All(o => o.Complete))
            {
                Succeed();
            }
        }

        public void ForceComplete() => Succeed();

        private void Succeed()
        {
            Complete();
            List<Thing> rewards = Economy.ProductionContracts.ContractMoney.Make((DefDatabase<ThingDef>.GetNamedSilentFail("HD_Money") ?? ThingDefOf.Silver), rewardSilver);
            if (rewardItems != null && rewardItems.Count > 0)
            {
                rewards.AddRange(QuestGoods.Make(rewardItems));
            }

            QuestGoods.Send(Find.AnyPlayerHomeMap, rewards);
            Economy.GameComponent_CompanyRelations.Current?.AdjustBaseTrust(TelegraphCompany.WhitmoreArms, rewardTrust);
            Find.SignalManager.SendSignal(new Signal(outSignal));
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref outSignal, "outSignal");
            Scribe_Values.Look(ref usage, "usage");
            Scribe_Collections.Look(ref objectives, "objectives", LookMode.Deep);
            Scribe_Values.Look(ref rewardSilver, "rewardSilver");
            Scribe_Values.Look(ref rewardTrust, "rewardTrust");
            Scribe_Collections.Look(ref rewardItems, "rewardItems", LookMode.Deep);
            Scribe_Collections.Look(ref equipment, "equipment", LookMode.Deep);
            Scribe_Collections.Look(ref ammunition, "ammunition", LookMode.Deep);
            Scribe_Values.Look(ref weaponLost, "weaponLost");
            Scribe_Values.Look(ref ammunitionGone, "ammunitionGone");
            Scribe_Values.Look(ref reported, "reported");
            Scribe_Values.Look(ref missedChecks, "missedChecks");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                rewardItems ??= new List<ThingDefCountClass>();
            }
        }
    }

    /// <summary>
    /// One damage event by the player's side against a pawn that counts, judged before the damage lands: a dead pawn no
    /// longer tells whether it was hostile, or a manhunter.
    /// </summary>
    public sealed class WeaponTrialHit
    {
        public Pawn victim;
        public ThingDef weapon, projectile;
        public float distance;
        public float healthBefore;
        public HashSet<BodyPartRecord> missingBefore;
        public bool died;
    }

    /// <summary>Serious harm: half of a pawn's health taken, an arm or leg severed, or a vital part destroyed.</summary>
    public static class WeaponTrialHarm
    {
        public const float HealthShare = 0.5f;

        private static readonly Lazy<HashSet<BodyPartTagDef>> tags = new Lazy<HashSet<BodyPartTagDef>>(() => new HashSet<BodyPartTagDef>
        {
            BodyPartTagDefOf.MovingLimbCore, BodyPartTagDefOf.MovingLimbSegment,
            BodyPartTagDefOf.ManipulationLimbCore, BodyPartTagDefOf.ManipulationLimbSegment,
            BodyPartTagDefOf.ConsciousnessSource, BodyPartTagDefOf.BloodPumpingSource, BodyPartTagDefOf.BreathingSource,
            BodyPartTagDefOf.BreathingPathway, BodyPartTagDefOf.BloodFiltrationSource, BodyPartTagDefOf.BloodFiltrationKidney,
            BodyPartTagDefOf.BloodFiltrationLiver, BodyPartTagDefOf.MetabolismSource,
        });

        public static HashSet<BodyPartRecord> MissingParts(Pawn pawn) =>
            new HashSet<BodyPartRecord>(pawn.health.hediffSet.hediffs.OfType<Hediff_MissingPart>().Select(h => h.Part));

        public static bool IsMajor(BodyPartRecord part) => part?.def.tags != null && part.def.tags.Any(tags.Value.Contains);
    }

    /// <summary>Attributes damage and deaths to the running weapon trials. Idle while no trial runs.</summary>
    public static class WeaponTrials
    {
        private static readonly List<QuestPart_WeaponTrial> active = new List<QuestPart_WeaponTrial>();

        /// <summary>The bullet whose impact is being resolved; damage itself names only the gun.</summary>
        [ThreadStatic] internal static ThingDef ImpactingProjectile;
        private static WeaponTrialHit current;

        public static bool Any => active.Count > 0;

        public static void Refresh()
        {
            active.Clear();
            if (Find.QuestManager != null)
            {
                active.AddRange(Find.QuestManager.QuestsListForReading.Where(q => q.State == QuestState.Ongoing)
                    .SelectMany(q => q.PartsListForReading.OfType<QuestPart_WeaponTrial>())
                    .Where(p => p.State == QuestPartState.Enabled));
            }
        }

        public static void Clear()
        {
            active.Clear();
            current = null;
        }

        /// <summary>Hostile to the colony, and neither a manhunter nor a scaria-sick animal.</summary>
        public static bool Counts(Pawn victim) =>
            !victim.Dead && victim.Faction != Faction.OfPlayer && victim.HostFaction != Faction.OfPlayer
            && victim.HostileTo(Faction.OfPlayer)
            && !(victim.RaceProps.Animal && (victim.InMentalState && victim.MentalStateDef.category == MentalStateCategory.Aggro
                || victim.health.hediffSet.HasHediff(HediffDefOf.Scaria)));

        public static WeaponTrialHit Begin(Pawn victim, DamageInfo dinfo)
        {
            Thing instigator = dinfo.Instigator;
            if (instigator?.Faction != Faction.OfPlayer || victim?.health == null || !Counts(victim))
            {
                return null;
            }

            WeaponTrialHit hit = new WeaponTrialHit
            {
                victim = victim, weapon = dinfo.Weapon, projectile = ImpactingProjectile,
                distance = instigator.PositionHeld.DistanceTo(victim.PositionHeld),
            };
            if (Matching(hit, harm: true).Any())
            {
                hit.healthBefore = victim.health.summaryHealth.SummaryHealthPercent;
                hit.missingBefore = WeaponTrialHarm.MissingParts(victim);
            }

            current = hit;
            return hit;
        }

        public static void Finish(WeaponTrialHit hit, WeaponTrialHit previous)
        {
            current = previous;
            if (hit == null)
            {
                return;
            }

            GameComponent_WeaponTrials memory = GameComponent_WeaponTrials.Current;
            if (hit.died)
            {
                memory?.Forget(hit.victim);
                Credit(hit, harm: false);
                Credit(hit, harm: true);
                return;
            }

            if (hit.missingBefore != null)
            {
                float lost = Math.Max(0f, hit.healthBefore - hit.victim.health.summaryHealth.SummaryHealthPercent);
                bool serious = WeaponTrialHarm.MissingParts(hit.victim).Any(p => !hit.missingBefore.Contains(p) && WeaponTrialHarm.IsMajor(p));
                if (memory?.AddHarm(hit.victim, lost) >= WeaponTrialHarm.HealthShare || serious)
                {
                    Credit(hit, harm: true);
                }
            }

            memory?.Remember(hit);
        }

        internal static WeaponTrialHit Current => current;

        /// <summary>
        /// A death: by the blow being resolved, or later from its wounds. A pawn that bleeds out counts for the last
        /// weapon the player's side hit it with, unless something else dealt the final blow.
        /// </summary>
        public static void Died(Pawn victim, DamageInfo? dinfo)
        {
            if (current?.victim == victim)
            {
                current.died = true;
                return;
            }

            WeaponTrialHit last = GameComponent_WeaponTrials.Current?.LastHit(victim);
            GameComponent_WeaponTrials.Current?.Forget(victim);
            if (last != null && dinfo?.Instigator == null)
            {
                Credit(last, harm: false);
                Credit(last, harm: true);
            }
        }

        private static IEnumerable<(QuestPart_WeaponTrial trial, WeaponTrialObjective objective)> Matching(WeaponTrialHit hit, bool harm) =>
            active.SelectMany(t => t.objectives, (t, o) => (t, o))
                .Where(x => x.o.seriousHarm == harm && !x.o.Complete && x.o.Matches(hit.victim, hit.weapon, hit.projectile, hit.distance));

        private static void Credit(WeaponTrialHit hit, bool harm)
        {
            // Completing a trial changes the active list.
            foreach ((QuestPart_WeaponTrial trial, WeaponTrialObjective objective) in Matching(hit, harm).ToList())
            {
                trial.Record(objective, hit.victim);
            }
        }
    }

    /// <summary>Per-pawn memory of the running trials: the last hit, and the health lost to weapons judged by harm.</summary>
    public sealed class GameComponent_WeaponTrials : GameComponent
    {
        private sealed class Memory : IExposable
        {
            public Pawn victim;
            public ThingDef weapon, projectile;
            public float distance, harm;

            public void ExposeData()
            {
                Scribe_References.Look(ref victim, "victim");
                Scribe_Defs.Look(ref weapon, "weapon");
                Scribe_Defs.Look(ref projectile, "projectile");
                Scribe_Values.Look(ref distance, "distance");
                Scribe_Values.Look(ref harm, "harm");
            }
        }

        private const int CleanupInterval = 2500;
        private List<Memory> memories = new List<Memory>();

        public GameComponent_WeaponTrials(Game game) => WeaponTrials.Clear();

        public static GameComponent_WeaponTrials Current => Verse.Current.Game?.GetComponent<GameComponent_WeaponTrials>();

        private Memory For(Pawn victim)
        {
            Memory memory = memories.Find(m => m.victim == victim);
            if (memory == null)
            {
                memories.Add(memory = new Memory { victim = victim });
            }

            return memory;
        }

        public void Remember(WeaponTrialHit hit)
        {
            Memory memory = For(hit.victim);
            memory.weapon = hit.weapon;
            memory.projectile = hit.projectile;
            memory.distance = hit.distance;
        }

        /// <summary>Adds lost health and returns the total.</summary>
        public float AddHarm(Pawn victim, float lost) => For(victim).harm += lost;

        public WeaponTrialHit LastHit(Pawn victim)
        {
            Memory memory = memories.Find(m => m.victim == victim);
            return memory == null ? null
                : new WeaponTrialHit { victim = victim, weapon = memory.weapon, projectile = memory.projectile, distance = memory.distance };
        }

        public void Forget(Pawn victim) => memories.RemoveAll(m => m.victim == victim);

        public override void LoadedGame() => WeaponTrials.Refresh();

        public override void GameComponentTick()
        {
            if (Find.TickManager.TicksGame % CleanupInterval != 0 || memories.Count == 0)
            {
                return;
            }

            if (WeaponTrials.Any)
            {
                memories.RemoveAll(m => m.victim == null || m.victim.Dead || m.victim.Destroyed || !m.victim.SpawnedOrAnyParentSpawned);
            }
            else
            {
                memories.Clear();
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                memories.RemoveAll(m => m.victim == null || m.victim.Dead || m.victim.Destroyed);
            }

            Scribe_Collections.Look(ref memories, "weaponTrialMemories", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                memories ??= new List<Memory>();
                memories.RemoveAll(m => m?.victim == null);
            }
        }
    }

    [HarmonyPatch(typeof(Bullet), "Impact")]
    public static class Patch_WeaponTrials_Projectile
    {
        public static void Prefix(Bullet __instance, out ThingDef __state)
        {
            __state = WeaponTrials.ImpactingProjectile;
            WeaponTrials.ImpactingProjectile = __instance.def;
        }

        public static void Finalizer(ThingDef __state) => WeaponTrials.ImpactingProjectile = __state;
    }

    [HarmonyPatch(typeof(Thing), nameof(Thing.TakeDamage))]
    public static class Patch_WeaponTrials_Damage
    {
        public readonly record struct State(bool Tracking, WeaponTrialHit Hit, WeaponTrialHit Previous);

        // First, so that the pawn is judged before other patches act on the hit.
        [HarmonyPriority(Priority.First)]
        public static void Prefix(Thing __instance, [HarmonyArgument(0)] DamageInfo dinfo, out State __state)
        {
            __state = default;
            if (WeaponTrials.Any && __instance is Pawn victim)
            {
                WeaponTrialHit previous = WeaponTrials.Current;
                __state = new State(true, WeaponTrials.Begin(victim, dinfo), previous);
            }
        }

        public static void Finalizer(State __state)
        {
            if (__state.Tracking)
            {
                WeaponTrials.Finish(__state.Hit, __state.Previous);
            }
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill))]
    public static class Patch_WeaponTrials_Death
    {
        public static void Prefix(Pawn __instance, out bool __state) => __state = WeaponTrials.Any && !__instance.Dead;

        public static void Postfix(Pawn __instance, [HarmonyArgument(0)] DamageInfo? dinfo, bool __state)
        {
            if (__state && __instance.Dead)
            {
                WeaponTrials.Died(__instance, dinfo);
            }
        }
    }
}
