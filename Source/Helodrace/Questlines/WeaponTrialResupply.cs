using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI.Group;

namespace Helodrace.Questlines
{
    /// <summary>
    /// A trial stops when its weapon is lost or its ammunition is used up. Paying resumes it with the record kept; the
    /// weapon and the ammunition are paid for and sent separately.
    /// </summary>
    public static class WeaponTrialResupply
    {
        private const float SilverPerSthaler = 5f;

        /// <summary>Market value in Sthaler, rounded up.</summary>
        public static int Price(IEnumerable<ThingDefCountClass> things) =>
            Math.Max(1, (int)Math.Ceiling(things.Sum(t => t.thingDef.BaseMarketValue * t.count) / SilverPerSthaler));

        /// <summary>Whether the player still has one of these, or a courier is bringing it.</summary>
        public static bool AnyHeld(ICollection<ThingDef> defs, Predicate<Thing> usable = null)
        {
            List<Thing> found = new List<Thing>();
            foreach (ThingDef def in defs)
            {
                foreach (Map map in Find.Maps)
                {
                    ThingOwnerUtility.GetAllThingsRecursively(map, ThingRequest.ForDef(def), found, true, Ours);
                    if (found.Any(t => usable == null || usable(t)))
                    {
                        return true;
                    }
                }

                foreach (Caravan caravan in Find.WorldObjects.Caravans.Where(c => c.IsPlayerControlled))
                {
                    ThingOwnerUtility.GetAllThingsRecursively(caravan, found);
                    if (found.Any(t => t.def == def && (usable == null || usable(t))))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool Ours(IThingHolder holder) =>
            holder is not Pawn pawn || pawn.Faction == Faction.OfPlayer || pawn.GetLord()?.LordJob is LordJob_QuestCourier;

        /// <summary>Rounds of <paramref name="ammunition"/> lying about, or loaded in one of the trial's weapons.</summary>
        public static bool AnyAmmunition(List<ThingDef> ammunition, List<ThingDef> weapons) =>
            AnyHeld(ammunition) || AnyHeld(weapons, t =>
                t.TryGetComp<CompRefuelable>() is { Fuel: >= 1f } fuel && ammunition.Any(fuel.Props.fuelFilter.Allows)
                || t.TryGetComp<CompM79Launcher>()?.Loaded == true);

        public static bool TryBuy(QuestPart_WeaponTrial trial, bool weapon, out string reason)
        {
            List<ThingDefCountClass> things = weapon ? trial.equipment : trial.ammunition;
            Map map = Find.AnyPlayerHomeMap;
            Pawn payer = map?.mapPawns.FreeColonistsSpawned.FirstOrDefault(p => !p.Downed && !p.InMentalState);
            reason = null;
            if (payer == null)
            {
                reason = "HD_Telegraph_OperatorUnavailable".Translate();
                return false;
            }

            if (!map.GetComponent<MapComponent_TelegraphNetwork>().TryPay(payer, Price(things), out reason))
            {
                return false;
            }

            QuestCourier.Send(map, QuestGoods.Make(things));
            trial.Recheck();
            return true;
        }

        private static DiaOption Option(QuestPart_WeaponTrial trial, bool weapon)
        {
            List<ThingDefCountClass> things = weapon ? trial.equipment : trial.ammunition;
            DiaOption option = new DiaOption((weapon ? "HD_WeaponTrial_BuyWeapon" : "HD_WeaponTrial_BuyAmmunition").Translate(
                string.Join(", ", things.Select(t => t.LabelCap)), Price(things).ToString("N0")))
            {
                resolveTree = true,
                action = () =>
                {
                    if (!TryBuy(trial, weapon, out string reason))
                    {
                        Messages.Message(reason, MessageTypeDefOf.RejectInput, false);
                    }
                    else if (trial.Stopped)
                    {
                        // Both were lost: the other half can be bought right away.
                        Open(trial);
                    }
                },
            };
            return option;
        }

        public static string Text(QuestPart_WeaponTrial trial) =>
            "HD_WeaponTrial_StoppedText".Translate(trial.quest.name, trial.MissingText).Resolve();

        public static IEnumerable<DiaOption> Options(QuestPart_WeaponTrial trial)
        {
            if (trial.WeaponLost)
            {
                yield return Option(trial, weapon: true);
            }

            if (trial.AmmunitionGone)
            {
                yield return Option(trial, weapon: false);
            }
        }

        public static void Open(QuestPart_WeaponTrial trial)
        {
            DiaNode node = new DiaNode(Text(trial));
            node.options.AddRange(Options(trial));
            node.options.Add(new DiaOption("PostponeLetter".Translate()) { resolveTree = true });
            Find.WindowStack.Add(new Dialog_NodeTree(node, title: "HD_WeaponTrial_StoppedLabel".Translate(trial.quest.name)));
        }
    }
}
