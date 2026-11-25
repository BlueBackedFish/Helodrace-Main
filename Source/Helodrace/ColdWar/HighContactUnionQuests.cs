using System;
using System.Collections.Generic;
using System.Linq;
using Helodrace.Economy.ProductionContracts;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace Helodrace
{
    /// <summary>
    /// A union route step done over the radio (steps 1, 2, 2C and 5): accepting the quest is making the call. It needs
    /// a powered radio on a home map (<see cref="QuestPart_HighContactLowRadio.HasPoweredRadio"/>) and, when
    /// <see cref="investmentValue"/> is set, <see cref="investmentGoods"/> worth that much silver on the same map,
    /// which are taken at acceptance as the colony's stake in the joint venture.
    /// </summary>
    public sealed class QuestNode_Root_HighContactUnionRadio : QuestNode
    {
        public int investmentValue;
        /// <summary>Goods the union takes, in the order they are taken.</summary>
        public List<ThingDef> investmentGoods = new List<ThingDef>();

        protected override bool TestRunInt(Slate slate) =>
            slate.Get<bool>(HighContactRoute_Union.AllowedFlag) && slate.Get<Faction>("unionFaction") != null;

        protected override void RunInt()
        {
            Quest quest = QuestGen.quest;
            Slate slate = QuestGen.slate;
            slate.Set("investment", investmentValue.ToString("N0"));
            slate.Set("goodsList", QuestPart_HighContactUnionRadio.GoodsList(investmentGoods));
            quest.AddPart(new QuestPart_HighContactUnionRadio { investmentValue = investmentValue, goods = investmentGoods.ToList() });
            quest.End(QuestEndOutcome.Success, inSignal: slate.Get<string>("inSignal"));
        }
    }

    public sealed class QuestPart_HighContactUnionRadio : QuestPart_RequirementsToAccept
    {
        public int investmentValue;
        public List<ThingDef> goods = new List<ThingDef>();
        /// <summary>Silver value actually taken; the route keeps it as the principal.</summary>
        public int paidValue;

        public static float UnitValue(ThingDef def) => Math.Max(0.01f, def.BaseMarketValue);

        public static string GoodsList(IEnumerable<ThingDef> defs) =>
            string.Join("\n", defs.Select(d => "  - " + "HD_HighContactUnion_GoodsLine".Translate(d.LabelCap, UnitValue(d).ToString("0.##")).Resolve()));

        /// <summary>Accepted goods stored on <paramref name="map"/>, in silver.</summary>
        public float ValueOn(Map map) => goods.Sum(d => ContractMoney.Available(map, d) * UnitValue(d));

        /// <summary>A home map with a working radio and the investment in goods, or null.</summary>
        private Map PayingMap() => Find.Maps.FirstOrDefault(m => m.IsPlayerHome && QuestPart_HighContactLowRadio.HasPoweredRadio(m)
            && (investmentValue <= 0 || ValueOn(m) >= investmentValue));

        public override AcceptanceReport CanAccept()
        {
            if (paidValue > 0 || PayingMap() != null)
            {
                return true;
            }

            if (!Find.Maps.Any(m => m.IsPlayerHome && QuestPart_HighContactLowRadio.HasPoweredRadio(m)))
            {
                return new AcceptanceReport("HD_HighContactUnion_NeedRadio".Translate());
            }

            return new AcceptanceReport("HD_HighContactUnion_NeedGoods".Translate(investmentValue.ToString("N0")));
        }

        /// <summary>
        /// Takes the goods in their listed order until the value is reached; the last kind is rounded up to whole
        /// units, so slightly more than the asked value can go in, and all of it counts as principal.
        /// </summary>
        public override void PreQuestAccept()
        {
            base.PreQuestAccept();
            if (paidValue > 0 || investmentValue <= 0)
            {
                return;
            }

            Map map = PayingMap();
            if (map == null)
            {
                Log.Error("[Helodrace] HIGH contact union investment could not be taken after the acceptance check.");
                return;
            }

            float left = investmentValue;
            float taken = 0f;
            List<string> lines = new List<string>();
            foreach (ThingDef def in goods)
            {
                if (left <= 0f)
                {
                    break;
                }

                float unit = UnitValue(def);
                int count = Math.Min(ContractMoney.Available(map, def), (int)Math.Ceiling(left / unit - 0.0001f));
                if (count <= 0 || !ContractMoney.TryTake(map, def, count))
                {
                    continue;
                }

                left -= count * unit;
                taken += count * unit;
                lines.Add("HD_HighContactUnion_GoodsTaken".Translate(def.label, count).Resolve());
            }

            paidValue = Math.Max(1, (int)Math.Round(taken));
            Messages.Message("HD_HighContactUnion_Invested".Translate(paidValue.ToString("N0"), string.Join(", ", lines), quest.name),
                MessageTypeDefOf.NeutralEvent, false);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref investmentValue, "investmentValue");
            Scribe_Collections.Look(ref goods, "goods", LookMode.Def);
            Scribe_Values.Look(ref paidValue, "paidValue");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                goods ??= new List<ThingDef>();
                goods.RemoveAll(d => d == null);
            }
        }
    }

    /// <summary>
    /// Step 4, Relay Network: relay points at <see cref="relayCount"/> world tiles along the caravan route from home to
    /// the nearest Vesenica settlement. A player caravan standing on a point installs one of the union's relays there.
    /// The relays are kept as quest state for now; see <see cref="QuestPart_HighContactUnionRelays.TryInstall"/> for
    /// where a craftable relay item will plug in.
    /// </summary>
    public sealed class QuestNode_Root_HighContactUnionRelays : QuestNode
    {
        public WorldObjectDef pointDef;
        public int relayCount = 3;

        /// <summary>The nearest Vesenica settlement reachable from home, and tiles spread evenly along the way to it.</summary>
        public static bool TryPlan(int count, out Settlement settlement, out List<PlanetTile> points)
        {
            settlement = null;
            points = new List<PlanetTile>();
            Map home = HighContactRoute_Empire.HomeMap();
            Faction high = GameComponent_HighContact.HighFaction;
            if (home == null || high == null || high.defeated || count <= 0)
            {
                return false;
            }

            PlanetTile origin = home.Tile;
            settlement = Find.WorldObjects.Settlements
                .Where(s => s.Faction == high && s.Tile.Valid && s.Tile.Layer == origin.Layer && Find.WorldReachability.CanReach(origin, s.Tile))
                .OrderBy(s => Find.WorldGrid.ApproxDistanceInTiles(origin, s.Tile))
                .FirstOrDefault();
            if (settlement == null)
            {
                return false;
            }

            List<PlanetTile> path;
            using (WorldPath found = origin.Layer.Pather.FindPath(origin, settlement.Tile, null))
            {
                if (found == null || !found.Found)
                {
                    return false;
                }

                path = found.NodesReversed.ToList();
                path.Reverse();
            }

            // Interior path tiles only (not home or the settlement), free of other world objects.
            List<int> free = Enumerable.Range(1, Math.Max(0, path.Count - 2)).Where(i => !Find.WorldObjects.AnyWorldObjectAt(path[i])).ToList();
            if (free.Count < count)
            {
                return false;
            }

            List<PlanetTile> chosen = new List<PlanetTile>();
            for (int k = 1; k <= count; k++)
            {
                int wanted = (path.Count - 1) * k / (count + 1);
                int pick = free.Where(i => !chosen.Contains(path[i])).OrderBy(i => Math.Abs(i - wanted)).First();
                chosen.Add(path[pick]);
            }

            points = chosen;

            return true;
        }

        public static string DescribePlan() =>
            TryPlan(3, out Settlement s, out List<PlanetTile> p) ? $"{s.Label}: {string.Join(", ", p)}" : "none";

        protected override bool TestRunInt(Slate slate) =>
            slate.Get<bool>(HighContactRoute_Union.AllowedFlag) && pointDef != null && TryPlan(relayCount, out _, out _);

        protected override void RunInt()
        {
            Quest quest = QuestGen.quest;
            Slate slate = QuestGen.slate;
            if (!TryPlan(relayCount, out Settlement settlement, out List<PlanetTile> tiles))
            {
                Log.Error("[Helodrace] HIGH contact union relay network passed its test run but found no relay points.");
                return;
            }

            string accepted = slate.Get<string>("inSignal");
            List<WorldObject> points = new List<WorldObject>();
            foreach (PlanetTile tile in tiles)
            {
                WorldObject point = WorldObjectMaker.MakeWorldObject(pointDef);
                point.Tile = tile;
                points.Add(point);
                quest.AddPart(new QuestPart_SpawnWorldObject { worldObject = point, inSignal = accepted });
            }

            slate.Set("settlement", settlement);
            slate.Set("settlementLabel", settlement.Label);
            slate.Set("relayCount", relayCount.ToString());
            string done = QuestGen.GenerateNewSignal("HighContactUnionRelaysDone");
            quest.AddPart(new QuestPart_HighContactUnionRelays { inSignalEnable = accepted, points = points, outSignalDone = done });
            quest.End(QuestEndOutcome.Success, inSignal: done);
        }
    }

    /// <summary>Installs a relay wherever a player caravan stops on one of the points; done when every point has one.</summary>
    public sealed class QuestPart_HighContactUnionRelays : QuestPartActivable
    {
        private const int CheckInterval = 250;

        public List<WorldObject> points = new List<WorldObject>();
        public string outSignalDone;
        public int installed;

        public int Total => installed + points.Count;

        public override void QuestPartTick()
        {
            base.QuestPartTick();
            if (State == QuestPartState.Enabled && Find.TickManager.TicksGame % CheckInterval == 0)
            {
                Check();
            }
        }

        private void Check()
        {
            points.RemoveAll(p => p == null || p.Destroyed);
            foreach (Caravan caravan in Find.WorldObjects.Caravans.ToList())
            {
                if (!caravan.IsPlayerControlled || caravan.pather.MovingNow)
                {
                    continue;
                }

                WorldObject point = points.FirstOrDefault(p => p.Tile == caravan.Tile);
                if (point != null)
                {
                    TryInstall(caravan, point);
                }
            }

            if (points.Count == 0)
            {
                Complete();
                Find.SignalManager.SendSignal(new Signal(outSignalDone));
            }
        }

        /// <summary>
        /// Installs one of the union's relays at <paramref name="point"/>. The relays are quest state for now: the
        /// union's three are counted by the points themselves. When the craftable relay item exists, this is where a
        /// relay must be taken from the caravan (<see cref="CaravanInventoryUtility.AllInventoryItems"/>), refusing
        /// with a message when it carries none, and the union's three relays are given as items at the start of the
        /// step (Docs/HighFaction_Contact.md, "중계기 아이템 연결 지점").
        /// </summary>
        private void TryInstall(Caravan caravan, WorldObject point)
        {
            points.Remove(point);
            installed++;
            point.Destroy();
            Messages.Message("HD_HighContactUnion_RelayInstalled".Translate(caravan.Label, installed, Total), caravan,
                MessageTypeDefOf.PositiveEvent, false);
        }

        public override void Cleanup()
        {
            base.Cleanup();
            foreach (WorldObject point in points)
            {
                if (point is { Spawned: true, Destroyed: false })
                {
                    point.Destroy();
                }
            }
        }

        public override IEnumerable<GlobalTargetInfo> QuestLookTargets
        {
            get
            {
                foreach (GlobalTargetInfo target in base.QuestLookTargets)
                {
                    yield return target;
                }

                foreach (WorldObject point in points)
                {
                    if (point is { Spawned: true })
                    {
                        yield return point;
                    }
                }
            }
        }

        public override string DescriptionPart => State == QuestPartState.Enabled
            ? "HD_HighContactUnion_RelayProgress".Translate(installed, Total).Resolve()
            : null;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref points, "points", LookMode.Reference);
            Scribe_Values.Look(ref outSignalDone, "outSignalDone");
            Scribe_Values.Look(ref installed, "installed");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                points ??= new List<WorldObject>();
                points.RemoveAll(p => p == null);
            }
        }
    }
}
