using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Helodrace.ModernWar;

// Starting weapons assembled from a preset other than the weapon's own spawn preset.
public sealed class ScenPart_StartingModularWeapon : ScenPart
{
    public ModularWeaponPresetDef preset;
    public int count = 1;

    public override string Summary(Scenario scen)
        => ScenSummaryList.SummaryWithList(scen, ScenPart_StartingThing_Defined.PlayerStartWithTag,
            ScenPart_StartingThing_Defined.PlayerStartWithIntro);

    public override IEnumerable<string> GetSummaryListEntries(string tag)
    {
        if (tag == ScenPart_StartingThing_Defined.PlayerStartWithTag && preset?.weaponDef != null)
            yield return "HD_StartingModularWeapon_Entry".Translate(
                GenLabel.ThingLabel(preset.weaponDef, null, count).CapitalizeFirst(), preset.label);
    }

    public override IEnumerable<Thing> PlayerStartingThings()
    {
        if (preset?.weaponDef == null) yield break;
        for (int i = 0; i < count; i++)
        {
            Thing weapon = ThingMaker.MakeThing(preset.weaponDef, GenStuff.DefaultStuffFor(preset.weaponDef));
            CompModularWeaponNode root = weapon.TryGetComp<CompModularWeaponNode>();
            string rejection = null;
            if (root == null || !root.TryApplyPreset(preset, out rejection))
                Log.Error("[Helodrace] Could not apply starting preset " + preset.defName + ": " + rejection);
            yield return weapon;
        }
    }

    public override IEnumerable<string> ConfigErrors()
    {
        foreach (string error in base.ConfigErrors()) yield return error;
        if (preset?.weaponDef == null) yield return "preset has no weapon";
        if (count <= 0) yield return "count must be positive";
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Defs.Look(ref preset, "preset");
        Scribe_Values.Look(ref count, "count", 1);
    }
}
