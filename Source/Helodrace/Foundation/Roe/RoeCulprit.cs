using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Helodrace.ModernWar;
using RimWorld;
using Verse;

namespace Helodrace.Foundation.Roe
{
    /// <summary>Who answers for a shot, a blast or damage.</summary>
    internal readonly struct RoeCulprit
    {
        internal static readonly List<Func<Thing, Thing>> Providers = new List<Func<Thing, Thing>>();
        // Rounds a drone has let go of carry no operator of their own.
        internal static readonly ConditionalWeakTable<Thing, Pawn> ReleasedBy = new ConditionalWeakTable<Thing, Pawn>();

        public readonly bool known;
        public readonly bool isPlayer;
        public readonly Thing thing;
        public readonly string id;
        public readonly string label;

        private RoeCulprit(Thing thing, bool isPlayer, string id, string label)
        {
            known = true;
            this.thing = thing;
            this.isPlayer = isPlayer;
            this.id = id;
            this.label = label;
        }

        /// <summary>Support the player's force called in when the caller is no longer known.</summary>
        internal static RoeCulprit PlayerSupport(string label) => new RoeCulprit(null, true, "support", label);

        internal static RoeCulprit Of(Thing source)
        {
            if (source == null) return default;
            for (int i = 0; i < Providers.Count; i++) source = Providers[i](source) ?? source;
            Faction owner = source.Faction;
            switch (source)
            {
                case FpvDrone drone:
                    owner = drone.OwnerFaction;
                    source = (Thing)drone.Operator ?? drone;
                    break;
                case FpvDroppedRound when ReleasedBy.TryGetValue(source, out Pawn pilot):
                    owner = pilot.Faction;
                    source = pilot;
                    break;
                case FixedWingUav uav:
                    owner = uav.OwnerFaction;
                    break;
                // The game names the building itself when it blows up on its own; only weapons answer for that.
                case Building building when !(building is Building_Turret) && !(building is Building_Trap):
                    return new RoeCulprit(source, false, source.ThingID, source.LabelCap.ToString());
            }
            bool player = owner != null && owner == Faction.OfPlayer;
            if (source is Pawn pawn)
            {
                // A brawl between colonists is not part of the operation, nor is what a prisoner does.
                if (pawn.IsPrisoner || pawn.MentalStateDef == MentalStateDefOf.SocialFighting) player = false;
                return new RoeCulprit(pawn, player, pawn.ThingID, pawn.LabelShortCap);
            }
            return new RoeCulprit(source, player, source.ThingID, source.LabelCap.ToString());
        }
    }

    /// <summary>Names who answers for everything that happens until it is disposed, where the game passes no instigator.</summary>
    internal sealed class RoeScope : IDisposable
    {
        internal static RoeScope Current { get; private set; }

        internal readonly RoeCulprit culprit;
        /// <summary>The target of a shot whose damage carries none.</summary>
        internal readonly Thing intended;
        internal readonly bool blast;
        /// <summary>Fire called in from off the map or from aircraft.</summary>
        internal readonly bool support;
        private readonly RoeScope previous;
        private bool disposed;

        internal RoeScope(RoeCulprit culprit, Thing intended = null, bool blast = false, bool support = false)
        {
            this.culprit = culprit;
            this.intended = intended;
            this.blast = blast;
            this.support = support;
            previous = Current;
            Current = this;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Current = previous;
        }

        internal static RoeCulprit Resolve(Thing instigator)
            => instigator != null ? RoeCulprit.Of(instigator) : Current?.culprit ?? default;
    }
}
