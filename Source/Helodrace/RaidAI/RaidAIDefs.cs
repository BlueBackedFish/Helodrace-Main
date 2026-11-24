using System.Collections.Generic;
using System.Linq;
using Helodrace.ModernWar;
using RimWorld;
using Verse;

namespace Helodrace.RaidAI
{
    public enum Echelon { Team, Squad, Platoon }

    // What a billet contributes to the fight. Read by the later fire control
    // and drills; generation only records it.
    public enum CombatFunction
    {
        Rifle, Carbine, SubmachineGun, AutomaticRifle, AutomaticRifleSupport, MachineGun,
        Grenadier, RocketLauncher, Marksman, Scout, Messenger, Radio, Medic, DroneOperator
    }

    // Who decides after the contact drill's first reaction (design 7).
    public enum ContactDrill
    {
        // Hold and wait for the unit leader (1945, centralized).
        AwaitOrders,
        // The team leader starts fire and movement on his own (modern, mission command).
        LeaderInitiative
    }

    /// <summary>A billet's role. Command roles carry the echelon they lead.</summary>
    public sealed class RaidRoleDef : Def
    {
        public CombatFunction combatFunction = CombatFunction.Rifle;
        // Command roles lead one echelon; others lead nothing.
        public bool command;
        public Echelon leads;
        // Higher authority wins a succession tie (platoon leader 80 ... rifleman 0).
        public int authority;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (authority < 0) yield return "authority must not be negative";
        }
    }

    /// <summary>One person in a unit template, with the gear the billet needs.</summary>
    public sealed class RaidBillet
    {
        public RaidRoleDef role;
        public PawnKindDef pawnKind;
        // Optional replacement for the PawnKind's weapon.
        public ModularWeaponPresetDef weaponPreset;
        public ThingDef weapon;
        public List<ThingDefCountClass> inventory = new List<ThingDefCountClass>();
        // Minifiable buildings carried packed (drones).
        public List<ThingDefCountClass> packedBuildings = new List<ThingDefCountClass>();
        public List<ThingDef> apparel = new List<ThingDef>();
        // Remove random utility apparel and non-food inventory the PawnKind rolled.
        public bool onlyIssuedGear;
        // The unit commander. Exactly one billet per unit.
        public bool commander;
        // Explicit order of succession inside the unit (0 first). -1: not in the explicit line.
        public int succession = -1;
        public int count = 1;
        public float extraPointCost;
    }

    public sealed class RaidChildUnit
    {
        public RaidUnitDef unit;
        public int count = 1;
    }

    /// <summary>A complete unit: its own billets plus child units. Only complete units are generated.</summary>
    public sealed class RaidUnitDef : Def
    {
        public Echelon echelon;
        public List<RaidBillet> billets = new List<RaidBillet>();
        public List<RaidChildUnit> children = new List<RaidChildUnit>();
        // Child unit commanders take over this unit after the explicit line, in child order.
        public bool childCommandersSucceed = true;

        public int Personnel => billets.Sum(b => b.count) + children.Sum(c => c.count * c.unit.Personnel);
        public float PointCost => billets.Sum(b => b.count * ((b.pawnKind?.combatPower ?? 0f) + b.extraPointCost))
            + children.Sum(c => c.count * c.unit.PointCost);
        public RaidBillet CommanderBillet => billets.FirstOrDefault(b => b.commander);

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (billets.Count == 0) yield return "a unit needs billets";
            if (billets.Count(b => b.commander) != 1) yield return "exactly one billet must be the commander";
            if (billets.Any(b => b.commander && b.count != 1)) yield return "the commander billet must have count 1";
            foreach (RaidBillet billet in billets)
            {
                if (billet.role == null) yield return "billet without role";
                if (billet.pawnKind == null) yield return "billet without pawnKind";
                if (billet.count < 1) yield return "billet count must be at least 1";
                if (billet.weapon != null && billet.weaponPreset != null) yield return "billet has both weapon and weaponPreset";
                if (billet.commander && (billet.role?.command != true || billet.role.leads != echelon)) yield return "commander role " + billet.role?.defName + " does not lead " + echelon;
                foreach (ThingDefCountClass item in billet.inventory)
                    if (item?.thingDef == null || item.count < 1) yield return "inventory entry without a thing or count";
                foreach (ThingDefCountClass packed in billet.packedBuildings)
                    if (packed?.thingDef == null) yield return "packed building entry without a thing";
                    else if (!packed.thingDef.Minifiable) yield return packed.thingDef.defName + " is not minifiable";
                foreach (ThingDef apparel in billet.apparel)
                    if (apparel?.IsApparel != true) yield return "apparel entry is not apparel";
            }
            foreach (RaidChildUnit child in children)
            {
                if (child.unit == null) { yield return "child without unit"; continue; }
                if (child.unit.echelon >= echelon) yield return "child " + child.unit.defName + " is not a lower echelon";
                if (child.count < 1) yield return "child count must be at least 1";
            }
        }
    }

    /// <summary>Everything that differs between the 1945 and the Marine doctrine.</summary>
    public sealed class RaidDoctrineDef : Def
    {
        // Candidate top-level units, any order.
        public List<RaidUnitDef> raidUnits = new List<RaidUnitDef>();
        // Share of the raid points a complete unit may overrun once.
        public float pointTolerance = 0.1f;
        // Cap with the "limit raids to one platoon" setting on.
        public int onePlatoonPersonnel = 45;
        // Confusion after a commander is lost before the successor takes over.
        public int commandLossTicks = 90;
        // Soldier brain decision cadence; events (fired on, enemy seen) decide sooner.
        public int soldierDecisionTicks = 20;
        public ContactDrill contactDrill = ContactDrill.LeaderInitiative;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (raidUnits.Count == 0) yield return "no raid units";
            if (raidUnits.Any(u => u == null)) yield return "null raid unit";
            if (pointTolerance < 0f || pointTolerance > 1f) yield return "pointTolerance must be within 0..1";
            if (commandLossTicks < 0) yield return "commandLossTicks must not be negative";
            if (soldierDecisionTicks < 15 || soldierDecisionTicks > 30) yield return "soldierDecisionTicks must be within 15..30";
        }
    }

    /// <summary>Marks a faction whose combat raids are generated by the doctrine raid AI.</summary>
    public sealed class RaidDoctrineExtension : DefModExtension
    {
        public RaidDoctrineDef doctrine;
    }
}
