using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Helodrace
{
    /// <summary>
    /// Links each Helod chemical dependency gene to every drug item that
    /// carries its chemical, including drugs added by other mods.
    /// </summary>
    public static class HelodGeneDrugLinks
    {
        public static void Apply()
        {
            Dictionary<ChemicalDef, List<ThingDef>> drugsByChemical = new Dictionary<ChemicalDef, List<ThingDef>>();
            foreach (ThingDef thing in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                ChemicalDef chemical = thing.GetCompProperties<CompProperties_Drug>()?.chemical;
                if (chemical == null)
                {
                    continue;
                }

                if (!drugsByChemical.TryGetValue(chemical, out List<ThingDef> drugs))
                {
                    drugsByChemical[chemical] = drugs = new List<ThingDef>();
                }

                drugs.Add(thing);
            }

            foreach (GeneDef gene in DefDatabase<GeneDef>.AllDefsListForReading)
            {
                if (gene.chemical == null || !gene.defName.StartsWith("HD_")
                    || !drugsByChemical.TryGetValue(gene.chemical, out List<ThingDef> drugs))
                {
                    continue;
                }

                gene.descriptionHyperlinks ??= new List<DefHyperlink>();
                foreach (ThingDef drug in drugs.OrderBy(d => d.label))
                {
                    if (!gene.descriptionHyperlinks.Any(link => link.def == drug))
                    {
                        gene.descriptionHyperlinks.Add(new DefHyperlink(drug));
                    }
                }
            }
        }
    }
}
