using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace Helodrace.Foundation
{
    /// <summary>
    /// Runs the screen effects of the ACM equipment on a map. The feed comes on when the first ACM runs during an ACM raid,
    /// stays on for the rest of the raid, and after it until every ACM left on the map is off. Each set-up jammer hides its
    /// own circle for as long as it runs. The effects themselves are not saved; they are put back every frame the map is
    /// on screen, so they return after loading and after a look at another map.
    /// </summary>
    public sealed class MapComponent_AcmRaid : MapComponent
    {
        private const int CheckInterval = 15;
        /// <summary>The feed dies by itself shortly after nobody renews it.</summary>
        private const int FeedTicks = 60;

        internal readonly List<CompAcmJammer> Jammers = new List<CompAcmJammer>();

        private List<AcmRaidCrew> crews = new List<AcmRaidCrew>();
        private bool feedOn;
        /// <summary>The switching-on effect waits until the player looks at this map.</summary>
        private bool powerOnPending;

        public MapComponent_AcmRaid(Map map) : base(map) { }

        public override void MapComponentTick()
        {
            if (GenTicks.TicksGame % CheckInterval != 0) return;
            for (int i = crews.Count - 1; i >= 0; i--)
            {
                if (crews[i].AnyLeaderActive(map)) continue;
                AcmRaidCrew crew = crews[i];
                crews.RemoveAt(i);
                crew.KillContractors(map);
            }
            bool raid = RaidPresent();
            if (!raid && !feedOn) return;
            if (feedOn == (feedOn && raid || AcmRunning())) return;
            feedOn = !feedOn;
            powerOnPending = feedOn;
            if (!feedOn && map == Find.CurrentMap) AcmScreen.StopFeed();
        }

        internal void AddCrew(AcmRaidCrew crew) => crews.Add(crew);

        public override void MapComponentUpdate()
        {
            if (!feedOn && Jammers.Count == 0 || map != Find.CurrentMap) return;
            if (feedOn && AcmScreen.StartFeed(map, FeedTicks, powerOnPending)) powerOnPending = false;
            for (int i = 0; i < Jammers.Count; i++)
            {
                CompAcmJammer jammer = Jammers[i];
                float radius = jammer.CurrentRadius;
                if (radius <= 0f) AcmScreen.StopJam(jammer.Jam);
                else if (AcmScreen.JamActive(jammer.Jam)) AcmScreen.SetJamRadius(jammer.Jam, radius);
                else jammer.Jam = AcmScreen.JamMapCircle(map, jammer.parent.Position, radius);
            }
        }

        private bool RaidPresent()
        {
            List<Lord> lords = map.lordManager.lords;
            for (int i = 0; i < lords.Count; i++)
                if (lords[i].LordJob is LordJob_AcmStage) return true;
            return false;
        }

        /// <summary>Jammers on the ground, and worn devices of enemies still at large. A prisoner's device does not count.</summary>
        private bool AcmRunning()
        {
            for (int i = 0; i < Jammers.Count; i++)
                if (Jammers[i].Running) return true;
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
                if (TargetDenial.IsProtected(pawns[i]) && !pawns[i].IsPrisoner && pawns[i].HostileTo(Faction.OfPlayer)) return true;
            return false;
        }

        public override void ExposeData()
        {
            Scribe_Collections.Look(ref crews, "acmCrews", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit) crews ??= new List<AcmRaidCrew>();
            Scribe_Values.Look(ref feedOn, "acmFeedOn");
            Scribe_Values.Look(ref powerOnPending, "acmPowerOnPending");
        }
    }
}
