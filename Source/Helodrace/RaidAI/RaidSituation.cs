using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Helodrace.RaidAI
{
    public enum ContactKind { Unknown, Rifle, Automatic, Turret, Melee, Vehicle }

    public enum ContactSource { DirectSight, IncomingFire, Report, Drone }

    public enum CommMedium { None, Voice, HandSignal, Whistle, Radio, Runner }

    /// <summary>
    /// One enemy as a unit knows it (design 2.2): where it was last seen or reported, what
    /// it is and how old the information is. The estimated cell stays where it was last
    /// observed; a hidden enemy's real position is never read.
    /// </summary>
    public sealed class ContactTrack
    {
        public int targetId = -1;
        public IntVec3 estimatedCell = IntVec3.Invalid;
        public int lastObservedTick;
        public ContactKind kind;
        public ContactSource source;
        public int estimatedRange;
        // When this enemy last fired on the unit (an IncomingFire observation); kept when sight later updates the track.
        public int lastFireTick = -99999;

        public const int MinRange = 8, MaxRange = 36;

        /// <summary>1 when just observed, falling linearly to 0 over <see cref="UnitSituation.ContactFadeTicks"/>.</summary>
        public float Confidence(int tick)
        {
            int age = tick - lastObservedTick;
            if (age < 0) age = 0;
            return age >= UnitSituation.ContactFadeTicks ? 0f : 1f - age / (float)UnitSituation.ContactFadeTicks;
        }

        public static int ClampRange(ContactKind kind, int range) => kind == ContactKind.Melee ? 0 : Math.Clamp(range, MinRange, MaxRange);

        /// <summary>What an observed shooter or building is and how far it reaches.</summary>
        public static void Classify(Thing thing, out ContactKind kind, out int range)
        {
            kind = ContactKind.Unknown;
            float reach = 20f;
            if (thing is Building_Turret turret)
            {
                kind = ContactKind.Turret;
                VerbProperties props = turret.AttackVerb?.verbProps;
                if (props != null) reach = props.range;
            }
            else if (thing is Pawn pawn)
            {
                VerbProperties props = pawn.equipment?.PrimaryEq?.PrimaryVerb?.verbProps;
                bool vehicle = pawn.RaceProps != null && !pawn.RaceProps.IsFlesh && pawn.BodySize >= 2f;
                if (props == null || props.IsMeleeAttack)
                {
                    kind = vehicle ? ContactKind.Vehicle : ContactKind.Melee;
                }
                else
                {
                    kind = vehicle ? ContactKind.Vehicle : props.burstShotCount > 1 ? ContactKind.Automatic : ContactKind.Rifle;
                    reach = props.range;
                }
            }
            range = ClampRange(kind, (int)reach);
        }
    }

    /// <summary>A unit's own picture of the enemy: only what it saw, was shot by, or was told.</summary>
    public sealed class UnitSituation
    {
        public const int MaxContacts = 16, ContactFadeTicks = 1200;
        // Contacts without an identity merge when reported this close to each other.
        public const int AnonymousMergeDistance = 3;

        public readonly List<ContactTrack> contacts = new List<ContactTrack>();

        public ContactTrack Find(int targetId, IntVec3 cell)
        {
            for (int i = 0; i < contacts.Count; i++)
            {
                ContactTrack track = contacts[i];
                if (targetId >= 0 ? track.targetId == targetId
                    : track.targetId < 0 && track.estimatedCell.IsValid && cell.IsValid
                      && track.estimatedCell.DistanceToSquared(cell) <= AnonymousMergeDistance * AnonymousMergeDistance)
                    return track;
            }
            return null;
        }

        /// <summary>Records an observation. Older information never overwrites newer.</summary>
        public ContactTrack Observe(int targetId, IntVec3 cell, ContactKind kind, ContactSource source, int range, int tick)
        {
            ContactTrack track = Find(targetId, cell);
            if (track == null)
            {
                if (contacts.Count >= MaxContacts)
                {
                    int oldest = 0;
                    for (int i = 1; i < contacts.Count; i++)
                        if (contacts[i].lastObservedTick < contacts[oldest].lastObservedTick) oldest = i;
                    contacts.RemoveAt(oldest);
                }
                track = new ContactTrack { targetId = targetId, lastObservedTick = int.MinValue };
                contacts.Add(track);
            }
            if (source == ContactSource.IncomingFire && tick > track.lastFireTick) track.lastFireTick = tick;
            if (track.lastObservedTick > tick || track.lastObservedTick == tick && source == ContactSource.Report && track.source != ContactSource.Report)
            {
                return track;
            }
            track.estimatedCell = cell;
            track.lastObservedTick = tick;
            track.kind = kind;
            track.source = source;
            track.estimatedRange = ContactTrack.ClampRange(kind, range);
            return track;
        }

        public void Prune(int tick)
        {
            for (int i = contacts.Count - 1; i >= 0; i--)
                if (tick - contacts[i].lastObservedTick >= ContactFadeTicks) contacts.RemoveAt(i);
        }

        /// <summary>The most certain live contact; the nearer one when equally certain.</summary>
        public ContactTrack BestNear(IntVec3 from, int tick)
        {
            ContactTrack best = null;
            float bestConfidence = 0f;
            int bestDistance = int.MaxValue;
            for (int i = 0; i < contacts.Count; i++)
            {
                ContactTrack track = contacts[i];
                float confidence = track.Confidence(tick);
                if (confidence <= 0f) continue;
                int distance = from.IsValid ? from.DistanceToSquared(track.estimatedCell) : 0;
                if (best == null || confidence > bestConfidence + 0.001f || confidence > bestConfidence - 0.001f && distance < bestDistance)
                {
                    best = track;
                    bestConfidence = confidence;
                    bestDistance = distance;
                }
            }
            return best;
        }
    }

    /// <summary>A contact report on its way from one unit's leader to another's.</summary>
    public sealed class CommMessage
    {
        public RaidUnit fromUnit, toUnit;
        public CommMedium medium;
        public int sentTick, deliverTick, hops;
        // When the reported contact was last observed; kept through every relay.
        public int observedTick;
        public int targetId, estimatedRange;
        public IntVec3 contactCell;
        public ContactKind contactKind;
    }

    /// <summary>
    /// The force's communication net (design 8.2): contact reports travel between unit
    /// leaders by the doctrine's PACE media with their delays, and are lost when no medium
    /// reaches. Not saved: reports in flight are lost on load, and situations rebuild.
    /// </summary>
    public sealed class RaidCommNet
    {
        public const int RadioDelay = 30, ModernVoiceDelay = 15, HandSignalDelay = 30, OldVoiceDelay = 20;
        public const float VoiceRange = 12f, CombatVoiceRange = 8f, HandSignalRange = 20f, WhistleRange = 40f, RunnerRange = 65f;
        // A receiver that already knows the contact this recently is not told again.
        public const int DuplicateWindowTicks = 120;

        public bool radioJammed;
        public readonly List<CommMessage> inFlight = new List<CommMessage>();
        public int deliveredCount, droppedCount;

        private static bool Able(Pawn p) => p != null && p.Spawned && !p.Dead && !p.Downed;

        /// <summary>The first medium of the doctrine's PACE plan that reaches between the two leaders.</summary>
        public bool TryResolveMedium(RaidForce force, RaidUnit from, RaidUnit to, Map map, int tick, out CommMedium medium, out int delayTicks)
        {
            medium = CommMedium.None;
            delayTicks = 0;
            // Severed command: nobody sends or receives for the unit.
            if (from == null || to == null || from.state == CommandState.Leaderless || to.state == CommandState.Leaderless) return false;
            Pawn sender = from.leader, receiver = to.leader;
            if (!Able(sender) || !Able(receiver) || sender.Map != map || receiver.Map != map) return false;
            bool inCombat = from.InContact(tick) || to.InContact(tick);
            float dist = sender.Position.DistanceTo(receiver.Position);
            float voice = inCombat ? CombatVoiceRange : VoiceRange;
            if (force.doctrine.contactDrill == ContactDrill.AwaitOrders)
            {
                // 1945: voice, whistle, runner.
                if (dist <= voice) { medium = CommMedium.Voice; delayTicks = OldVoiceDelay; return true; }
                if (dist <= WhistleRange) { medium = CommMedium.Whistle; delayTicks = 0; return true; }
                if (dist <= RunnerRange) { medium = CommMedium.Runner; delayTicks = Math.Clamp((int)(dist * 4f), 60, 360); return true; }
                return false;
            }
            // Modern: radio, voice, hand signals.
            if (!RaidSupportFire.IsRadioJammed(force, tick)) { medium = CommMedium.Radio; delayTicks = RadioDelay; return true; }
            if (dist <= voice) { medium = CommMedium.Voice; delayTicks = ModernVoiceDelay; return true; }
            if (dist <= HandSignalRange && GenSight.LineOfSight(sender.Position, receiver.Position, map))
            {
                medium = CommMedium.HandSignal; delayTicks = HandSignalDelay; return true;
            }
            return false;
        }

        /// <summary>Sends a contact report. False when it was a duplicate or no medium reached (dropped).</summary>
        public bool SendContactReport(RaidForce force, RaidUnit from, RaidUnit to, ContactTrack track, Map map, int tick, int hops = 0)
        {
            if (track == null || to == null || to == from) return false;
            for (int i = 0; i < inFlight.Count; i++)
                if (inFlight[i].toUnit == to && inFlight[i].targetId == track.targetId
                    && (track.targetId >= 0 || inFlight[i].contactCell == track.estimatedCell)) return false;
            ContactTrack known = to.Situation.Find(track.targetId, track.estimatedCell);
            if (known != null && known.lastObservedTick + DuplicateWindowTicks >= track.lastObservedTick) return false;
            if (!TryResolveMedium(force, from, to, map, tick, out CommMedium medium, out int delay))
            {
                droppedCount++;
                return false;
            }
            inFlight.Add(new CommMessage
            {
                fromUnit = from, toUnit = to, medium = medium, sentTick = tick, deliverTick = tick + delay, hops = hops,
                observedTick = track.lastObservedTick, targetId = track.targetId, estimatedRange = track.estimatedRange,
                contactCell = track.estimatedCell, contactKind = track.kind
            });
            return true;
        }

        /// <summary>Reports a contact to the unit's parent and sibling units.</summary>
        public void Broadcast(RaidForce force, RaidUnit from, ContactTrack track, Map map, int tick, int hops = 0, RaidUnit except = null)
        {
            RaidUnit parent = from?.parent;
            if (parent == null) return;
            if (parent != except) SendContactReport(force, from, parent, track, map, tick, hops);
            List<RaidUnit> siblings = parent.children;
            for (int i = 0; i < siblings.Count; i++)
                if (siblings[i] != from && siblings[i] != except) SendContactReport(force, from, siblings[i], track, map, tick, hops);
        }

        /// <summary>Delivers due reports; a report reaching a unit is relayed once to its parent and siblings.</summary>
        public void Tick(RaidForce force, Map map, int tick)
        {
            // Backward, so relays appended during the pass wait for a later tick.
            for (int i = inFlight.Count - 1; i >= 0; i--)
            {
                CommMessage msg = inFlight[i];
                if (tick < msg.deliverTick) continue;
                inFlight.RemoveAt(i);
                RaidUnit to = msg.toUnit;
                if (to.state == CommandState.Leaderless || !HasPresent(to, map))
                {
                    droppedCount++;
                    continue;
                }
                ContactTrack track = to.Situation.Observe(msg.targetId, msg.contactCell, msg.contactKind, ContactSource.Report, msg.estimatedRange, msg.observedTick);
                deliveredCount++;
                MapComponent_RaidSpatialField.For(map)?.QueueThreatCast(force.faction, msg.targetId, msg.contactCell, msg.contactKind, msg.estimatedRange, msg.observedTick);
                if (msg.hops < 1) Broadcast(force, to, track, map, tick, msg.hops + 1, msg.fromUnit);
            }
        }

        private static bool HasPresent(RaidUnit unit, Map map)
        {
            List<RaidMember> members = unit.members;
            for (int i = 0; i < members.Count; i++)
            {
                Pawn p = members[i].pawn;
                if (Able(p) && p.Map == map) return true;
            }
            for (int i = 0; i < unit.children.Count; i++)
                if (HasPresent(unit.children[i], map)) return true;
            return false;
        }
    }
}
