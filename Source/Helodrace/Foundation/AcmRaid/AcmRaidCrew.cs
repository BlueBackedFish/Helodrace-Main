using System.Collections.Generic;
using Helodrace.Foundation.Suspects;
using RimWorld;
using Verse;

namespace Helodrace.Foundation
{
    /// <summary>
    /// The people of one ACM raid. Kept apart from the raid's lord, which drops the downed and ends with its last member:
    /// the charges on the contractors go off wherever they lie once the last leader is dead, down, surrendered or gone.
    /// </summary>
    public sealed class AcmRaidCrew : IExposable
    {
        /// <summary>Covers the contractor's own cell only.</summary>
        private const float BlastRadius = 0.9f;

        private List<Pawn> leaders, contractors;

        public AcmRaidCrew() { }

        public AcmRaidCrew(List<Pawn> leaders, List<Pawn> contractors)
        {
            this.leaders = leaders;
            this.contractors = contractors;
        }

        internal bool AnyLeaderActive(Map map)
        {
            for (int i = 0; i < leaders.Count; i++)
            {
                Pawn pawn = leaders[i];
                if (pawn.Spawned && pawn.Map == map && !pawn.Dead && !pawn.Downed && !pawn.IsPrisoner && !GaveUp(pawn)) return true;
            }
            return false;
        }

        private static bool GaveUp(Pawn pawn) => SuspectRegistry.HasSurrendered(pawn) && !SuspectRegistry.IsFeigning(pawn);

        /// <summary>Kills every contractor still on the map, prisoners included. One who joined the player is spared.</summary>
        internal void KillContractors(Map map)
        {
            bool any = false;
            foreach (Pawn pawn in contractors)
            {
                if (pawn.Dead || pawn.MapHeld != map || pawn.Faction == Faction.OfPlayer) continue;
                any = true;
                GenExplosion.DoExplosion(pawn.PositionHeld, map, BlastRadius, DamageDefOf.Bomb, null);
                if (!pawn.Dead) pawn.Kill(null);
            }
            if (any) Messages.Message("HD_AcmRaid_ContractorsKilled".Translate(), MessageTypeDefOf.NeutralEvent);
        }

        public void ExposeData()
        {
            Scribe_Collections.Look(ref leaders, "leaders", LookMode.Reference);
            Scribe_Collections.Look(ref contractors, "contractors", LookMode.Reference);
            if (Scribe.mode != LoadSaveMode.PostLoadInit) return;
            // The dead may not be saved any more.
            (leaders ??= new List<Pawn>()).RemoveAll(pawn => pawn == null);
            (contractors ??= new List<Pawn>()).RemoveAll(pawn => pawn == null);
        }
    }
}
