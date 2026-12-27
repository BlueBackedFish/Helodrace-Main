using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Vector2 = System.Numerics.Vector2;

namespace Helodrace.Foundation.Roe
{
    /// <summary>One operation under rules of engagement on one map: what the player's force did, as it does it.</summary>
    public sealed class RoeOperation : IExposable
    {
        /// <summary>A shell in flight and its blast: an unlinked blast this soon after a launch is that launch's.</summary>
        private const int BlastLinkTicks = 900;
        /// <summary>Burning long after the shot still belongs to it.</summary>
        private const int LingeringTicks = 2500;
        private const float SupportOriginDistance = 5f;

        public string id = "";
        public string label = "";
        public RulesOfEngagementDef rules;
        public int startTick;
        public bool realTime;
        public List<RoeViolation> violations = new List<RoeViolation>();
        public List<RoeCasualty> casualties = new List<RoeCasualty>();
        public List<RoePropertyLoss> property = new List<RoePropertyLoss>();
        private List<int> explosiveTicks = new List<int>();
        private Dictionary<string, int> downedTicks = new Dictionary<string, int>();

        [Unsaved] internal Map map;
        [Unsaved] private Dictionary<string, RoeCasualty> casualtyIndex;
        // One trigger pull can launch several projectiles (pellets, duplex rounds) in the same tick.
        [Unsaved] private string lastShooter;
        [Unsaved] private ThingDef lastProjectile;
        [Unsaved] private int lastShotTick = -1;

        public Map Map => map;

        public void ExposeData()
        {
            Scribe_Values.Look(ref id, "id", "");
            Scribe_Values.Look(ref label, "label", "");
            Scribe_Defs.Look(ref rules, "rules");
            Scribe_Values.Look(ref startTick, "startTick");
            Scribe_Values.Look(ref realTime, "realTime");
            Scribe_Collections.Look(ref violations, "violations", LookMode.Deep);
            Scribe_Collections.Look(ref casualties, "casualties", LookMode.Deep);
            Scribe_Collections.Look(ref property, "property", LookMode.Deep);
            Scribe_Collections.Look(ref explosiveTicks, "explosiveTicks", LookMode.Value);
            Scribe_Collections.Look(ref downedTicks, "downedTicks", LookMode.Value, LookMode.Value);
            if (Scribe.mode != LoadSaveMode.PostLoadInit) return;
            violations ??= new List<RoeViolation>();
            casualties ??= new List<RoeCasualty>();
            property ??= new List<RoePropertyLoss>();
            explosiveTicks ??= new List<int>();
            downedTicks ??= new Dictionary<string, int>();
        }

        // ---- People ----

        /// <summary>Status now, with someone who has only just gone down still part of the fight. Null for anything but a person.</summary>
        internal RoePersonStatus? StatusOf(Pawn pawn)
        {
            RoePersonStatus? status = RoePeople.StatusOf(pawn);
            if (status == RoePersonStatus.Protected && pawn.Downed && !pawn.IsPrisoner && rules.force != null
                && downedTicks.TryGetValue(pawn.ThingID, out int downed) && GenTicks.TicksGame - downed < rules.force.downedGraceTicks)
                return RoePersonStatus.Combatant;
            return status;
        }

        internal void NotifyDowned(Pawn pawn) => downedTicks[pawn.ThingID] = GenTicks.TicksGame;

        private RoeCasualty CasualtyOf(Pawn pawn, RoePersonStatus status)
        {
            if (casualtyIndex == null)
            {
                casualtyIndex = new Dictionary<string, RoeCasualty>();
                foreach (RoeCasualty known in casualties) casualtyIndex[known.pawnId] = known;
            }
            if (casualtyIndex.TryGetValue(pawn.ThingID, out RoeCasualty casualty)) return casualty;
            casualty = new RoeCasualty { pawnId = pawn.ThingID, label = pawn.LabelShortCap, status = status, marketValue = pawn.MarketValue };
            casualties.Add(casualty);
            casualtyIndex[pawn.ThingID] = casualty;
            return casualty;
        }

        private static void Blame(RoeCasualty casualty, RoeCulprit culprit, RoePersonStatus status, bool intentional)
        {
            if (casualty.harm == RoeHarm.None)
            {
                casualty.status = status;
                casualty.culpritId = culprit.id;
                casualty.culpritLabel = culprit.label;
            }
            casualty.intentional |= intentional;
        }

        internal void NotifyHurt(Pawn pawn, RoePersonStatus status, RoeCulprit culprit, bool intentional, float damage)
        {
            RoeCasualty casualty = CasualtyOf(pawn, status);
            if (culprit.isPlayer) Blame(casualty, culprit, status, intentional);
            if (!pawn.Dead) RoeLedger.ApplyDamage(casualty, damage, culprit.isPlayer, pawn.Downed);
        }

        internal void NotifyDeath(Pawn pawn, RoePersonStatus? status, RoeCulprit culprit, RoeKiller killer, bool intentional)
        {
            RoeCasualty casualty = null;
            if (status.HasValue && status.Value != RoePersonStatus.Combatant && killer != RoeKiller.Unknown) casualty = CasualtyOf(pawn, status.Value);
            else casualty = casualties.Find(c => c.pawnId == pawn.ThingID);
            if (casualty == null) return;
            if (killer == RoeKiller.Player && status.HasValue && status.Value != RoePersonStatus.Combatant) Blame(casualty, culprit, status.Value, intentional);
            RoeLedger.ApplyDeath(casualty, killer);
            if (casualty.harm != RoeHarm.Killed) return;
            foreach (RoeViolation violation in violations)
                if (violation.victimIds.Contains(casualty.pawnId)) violation.harm = RoeHarm.Killed;
        }

        // ---- Property ----

        internal void NotifyProperty(Thing thing, RoePropertyOwner owner, float value, bool destroyed)
        {
            if (value <= 0f) return;
            RoePropertyLoss loss = property.Find(p => p.owner == owner && p.defName == thing.def.defName);
            if (loss == null)
            {
                loss = new RoePropertyLoss { owner = owner, defName = thing.def.defName, label = thing.def.LabelCap.ToString() };
                property.Add(loss);
            }
            loss.value += value;
            if (destroyed) loss.destroyed++;
        }

        // ---- Violations ----

        internal RoeViolation Record(RoeViolationKind kind, RoeCulprit culprit, string weapon, int rounds, int window = RoeLedger.MergeWindow,
            string detailKey = "", string detailLabel = "", RoeHarm harm = RoeHarm.None, params Thing[] victims)
        {
            int tick = GenTicks.TicksGame;
            var candidate = new RoeViolation
            {
                kind = kind, detailKey = detailKey, detailLabel = detailLabel, firstTick = tick, lastTick = tick, rounds = rounds,
                culpritId = culprit.id, culpritLabel = culprit.label, weaponLabel = weapon ?? "", harm = harm
            };
            foreach (Thing victim in victims)
            {
                candidate.victimIds.Add(victim.ThingID);
                candidate.victimLabels.Add(victim is Pawn pawn ? pawn.LabelShortCap : victim.LabelCap.ToString());
            }
            RoeViolation recorded = RoeLedger.Record(violations, candidate, window, out bool isNew);
            if (!isNew) return recorded;
            if (rules.announceViolations)
                Messages.Message("HD_Roe_ViolationMessage".Translate(RoeText.Kind(recorded.kind), recorded.culpritLabel),
                    culprit.thing != null && culprit.thing.Spawned ? new LookTargets(culprit.thing) : LookTargets.Invalid,
                    MessageTypeDefOf.CautionInput, false);
            RulesOfEngagement.Notify(this, recorded);
            return recorded;
        }

        private void JudgeForce(RoeCulprit culprit, string weapon, List<RoeWeaponCategoryDef> categories, float radius, bool overhead, bool support,
            int rounds, int window)
        {
            RoeForceRule rule = rules.force;
            if (rule == null) return;
            RoeForceLevel level = RoeWeaponProfile.LevelOf(categories, radius, overhead, support, rule);
            if (level > rule.maxLevel)
                Record(RoeViolationKind.ExcessiveForce, culprit, weapon, rounds, window, level.ToString(), RoeText.Level(level));
            if (level == RoeForceLevel.SmallArms || rule.maxExplosives <= 0) return;
            // A blast whose launch was counted moments ago is not another explosive.
            if (rounds == 0 && explosiveTicks.Any(tick => GenTicks.TicksGame - tick < BlastLinkTicks)) return;
            if (RoeLedger.CountExplosive(explosiveTicks, GenTicks.TicksGame, rule.explosiveWindowTicks, rule.maxExplosives))
                Record(RoeViolationKind.ExplosiveRate, culprit, weapon, 1);
        }

        private void JudgeWeapon(RoeCulprit culprit, string weapon, ThingDef weaponDef, ThingDef projectile, DamageDef damage,
            List<RoeWeaponCategoryDef> categories, int rounds, int window)
        {
            RoeWeaponRule rule = rules.weapons;
            if (rule == null) return;
            foreach (RoeWeaponCategoryDef category in categories)
            {
                if (!rule.categories.Contains(category)) continue;
                Record(RoeViolationKind.BannedWeapon, culprit, weapon, rounds, window, category.defName, category.LabelCap.ToString());
                return;
            }
            Def banned = weaponDef != null && rule.weapons.Contains(weaponDef) ? weaponDef
                : projectile != null && rule.projectiles.Contains(projectile) ? projectile
                : damage != null && rule.damageDefs.Contains(damage) ? damage : null;
            if (banned != null)
                Record(RoeViolationKind.BannedWeapon, culprit, weapon, rounds, window, banned.defName, banned.LabelCap.ToString());
        }

        // ---- Events ----

        internal void NotifyLaunch(Projectile projectile, RoeCulprit culprit, Thing launcher, Vector2 origin, LocalTargetInfo intended, Thing equipment)
        {
            RoeWeaponProfile profile = RoeWeaponProfile.For(projectile.def);
            if (profile.secondary) return;
            int tick = GenTicks.TicksGame;
            if (lastShotTick == tick && lastProjectile == projectile.def && lastShooter == culprit.id) return;
            lastShotTick = tick;
            lastProjectile = projectile.def;
            lastShooter = culprit.id;

            ThingDef weaponDef = equipment?.def;
            string weapon = (weaponDef ?? projectile.def).LabelCap.ToString();
            JudgeWeapon(culprit, weapon, weaponDef, projectile.def, projectile.def.projectile?.damageDef, profile.categories, 1, RoeLedger.MergeWindow);
            if (!profile.harmful) return;

            bool atLauncher = launcher != null && launcher.Spawned && launcher.Map == map
                && Vector2.Distance(origin, new Vector2(launcher.Position.x + 0.5f, launcher.Position.z + 0.5f)) <= SupportOriginDistance;
            JudgeForce(culprit, weapon, profile.categories, profile.explosionRadius, profile.overhead, !atLauncher, 1, RoeLedger.MergeWindow);

            Thing target = intended.Thing;
            if (rules.force?.forbidNonThreatFire == true && target != null && target != launcher && IsNonThreat(target))
                Record(RoeViolationKind.NonThreatFire, culprit, weapon, 1, victims: target);

            if (rules.fireLine == null || !rules.fireLine.judgeNearMisses || !atLauncher || profile.lobbed || !intended.IsValid) return;
            var end = new Vector2(intended.Cell.x + 0.5f, intended.Cell.z + 0.5f);
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            int rounds = 1; // one shot, however many people stand on its line
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn person = pawns[i];
                if (person == launcher || person == culprit.thing || person == target) continue;
                // Geometry first: it is far cheaper than judging a person's status.
                if (!RoeFireLine.Blocks(origin, end, new Vector2(person.Position.x + 0.5f, person.Position.z + 0.5f),
                    rules.fireLine.clearDistance, rules.fireLine.halfWidth)) continue;
                RoePersonStatus? status = StatusOf(person);
                if (!status.HasValue || status.Value == RoePersonStatus.Combatant) continue;
                Record(RoeViolationKind.LineObstructed, culprit, weapon, rounds, victims: person);
                rounds = 0;
            }
        }

        private bool IsNonThreat(Thing target)
        {
            if (target is Pawn pawn)
            {
                RoePersonStatus? status = StatusOf(pawn);
                return status.HasValue && status.Value != RoePersonStatus.Combatant;
            }
            return target is Building && target.Faction != null && target.Faction != Faction.OfPlayer && !target.Faction.HostileTo(Faction.OfPlayer);
        }

        /// <summary>A blast that no projectile carried: placed charges, bombs from aircraft, drones.</summary>
        internal void NotifyBlast(Explosion explosion, RoeCulprit culprit)
        {
            List<RoeWeaponCategoryDef> categories = DefDatabase<RoeWeaponCategoryDef>.AllDefsListForReading
                .Where(c => c.Matches(explosion.damType, explosion.postExplosionGasType)).ToList();
            string weapon = (explosion.weapon?.LabelCap ?? explosion.damType.LabelCap).ToString();
            JudgeWeapon(culprit, weapon, explosion.weapon, null, explosion.damType, categories, 0, BlastLinkTicks);
            if (RoeWeaponProfile.Harmful(explosion.damType, categories))
                JudgeForce(culprit, weapon, categories, explosion.radius, false, RoeScope.Current?.support == true, 0, BlastLinkTicks);
        }

        internal void NotifyHit(Pawn victim, RoePersonStatus status, RoeCulprit culprit, DamageInfo dinfo, bool intentional, bool lingering)
        {
            RoeHarm harm = victim.Dead ? RoeHarm.Killed : victim.Downed ? RoeHarm.Incapacitated : RoeHarm.Wounded;
            string weapon = (dinfo.Weapon?.LabelCap ?? dinfo.Def.LabelCap).ToString();
            int window = lingering ? LingeringTicks : RoeLedger.MergeWindow;
            if (intentional)
            {
                if (rules.force?.forbidNonThreatFire == true)
                    Record(RoeViolationKind.NonThreatFire, culprit, weapon, 0, window, harm: harm, victims: victim);
            }
            else if (rules.fireLine != null)
            {
                Record(RoeViolationKind.StrayHit, culprit, weapon, 0, window, harm: harm, victims: victim);
            }
        }

        // ---- End ----

        internal RoeReport Finish()
        {
            // Someone the player's force wounded may have collapsed later from blood loss.
            if (map?.mapPawns != null)
                foreach (Pawn pawn in map.mapPawns.AllPawns)
                {
                    if (pawn.Dead || !pawn.Downed) continue;
                    RoeCasualty casualty = casualties.Find(c => c.pawnId == pawn.ThingID);
                    if (casualty != null && casualty.harm == RoeHarm.Wounded && casualty.playerDamage >= casualty.otherDamage)
                        casualty.harm = RoeHarm.Incapacitated;
                }
            return new RoeReport
            {
                operationId = id, operationLabel = label, rules = rules, mapLabel = map?.Parent?.LabelCap ?? "",
                startTick = startTick, realTime = realTime, endTick = GenTicks.TicksGame, violations = violations, casualties = casualties, property = property,
                assessment = RoeAssessor.Assess(violations, casualties, property, rules.tariff)
            };
        }
    }

    public static class RoePeople
    {
        internal static readonly List<Func<Pawn, RoePersonStatus?>> Providers = new List<Func<Pawn, RoePersonStatus?>>();

        /// <summary>What a person is to the player's force now; null for animals, machines and the undead.</summary>
        public static RoePersonStatus? StatusOf(Pawn pawn)
        {
            if (pawn?.RaceProps == null || !pawn.RaceProps.Humanlike || pawn.IsSubhuman) return null;
            for (int i = 0; i < Providers.Count; i++)
            {
                RoePersonStatus? provided = Providers[i](pawn);
                if (provided.HasValue) return provided;
            }
            if (pawn.IsPrisoner)
                return !pawn.Downed && PrisonBreakUtility.IsPrisonBreaking(pawn) ? RoePersonStatus.Combatant : RoePersonStatus.Protected;
            if (pawn.InAggroMentalState && !pawn.Downed) return RoePersonStatus.Combatant;
            if (pawn.Faction == Faction.OfPlayer) return RoePersonStatus.Friendly;
            if (!pawn.HostileTo(Faction.OfPlayer))
                return pawn.Faction != null && pawn.Faction.PlayerRelationKind == FactionRelationKind.Ally ? RoePersonStatus.Friendly : RoePersonStatus.Civilian;
            return pawn.Downed || IsHarmless(pawn) ? RoePersonStatus.Protected : RoePersonStatus.Combatant;
        }

        // An unarmed raider may still be a brawler on the way in: only one who flees or is no fighter is out of the fight.
        private static bool IsHarmless(Pawn pawn)
        {
            if (pawn.equipment?.Primary != null) return false;
            if (pawn.MentalStateDef == MentalStateDefOf.PanicFlee) return true;
            if (pawn.mindState?.enemyTarget != null || pawn.CurJobDef == JobDefOf.AttackMelee || pawn.CurJobDef == JobDefOf.AttackStatic) return false;
            return pawn.WorkTagIsDisabled(WorkTags.Violent) || !pawn.kindDef.isFighter;
        }
    }
}
