using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Helodrace
{
    /// <summary>What a weapon shipment incident drops.</summary>
    public sealed class WeaponShipmentExtension : DefModExtension
    {
        public ThingDef weapon;
        public List<ThingDefCountRangeClass> ammunition = new List<ThingDefCountRangeClass>();
        // Letter used when the player already has the weapon and only ammunition arrives.
        [MustTranslate] public string ammunitionLetterLabel;
        [MustTranslate] public string ammunitionLetterText;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (weapon?.Minifiable != true) yield return "weapon must be a minifiable building";
            if (ammunition.NullOrEmpty()) yield return "ammunition is empty";
            if (ammunitionLetterLabel.NullOrEmpty() || ammunitionLetterText.NullOrEmpty()) yield return "ammunition letter is empty";
        }
    }

    /// <summary>
    /// Cargo pods bring an emplaced weapon that cannot be built, with ammunition that cannot be made.
    /// While the player still has the weapon, later shipments hold only ammunition.
    /// </summary>
    public sealed class IncidentWorker_WeaponShipment : IncidentWorker
    {
        private WeaponShipmentExtension Shipment => def.GetModExtension<WeaponShipmentExtension>();

        protected override bool CanFireNowSub(IncidentParms parms) =>
            base.CanFireNowSub(parms) && Shipment != null && parms.target is Map;

        public static bool PlayerHas(ThingDef weapon)
        {
            foreach (Map map in Find.Maps)
            {
                if (map.listerThings.ThingsOfDef(weapon).Any(t => t.Faction == Faction.OfPlayer)) return true;
                if (map.listerThings.ThingsInGroup(ThingRequestGroup.MinifiedThing).Any(t => t.GetInnerIfMinified().def == weapon)) return true;
            }
            return false;
        }

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            WeaponShipmentExtension shipment = Shipment;
            if (shipment == null || !(parms.target is Map map)) return false;

            bool ammunitionOnly = PlayerHas(shipment.weapon);
            var things = new List<Thing>();
            if (!ammunitionOnly) things.Add(ThingMaker.MakeThing(shipment.weapon).MakeMinified());
            foreach (ThingDefCountRangeClass entry in shipment.ammunition)
                things.AddRange(Airdrop.AirResupply.Stacks(entry.thingDef, entry.countRange.RandomInRange));

            IntVec3 cell = DropCellFinder.RandomDropSpot(map);
            DropPodUtility.DropThingsNear(cell, map, things, 110, canInstaDropDuringInit: false, leaveSlag: true);
            SendStandardLetter(ammunitionOnly ? shipment.ammunitionLetterLabel : def.letterLabel,
                ammunitionOnly ? shipment.ammunitionLetterText : def.letterText,
                def.letterDef, parms, new TargetInfo(cell, map));
            return true;
        }
    }
}
