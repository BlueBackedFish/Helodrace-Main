using HarmonyLib;
using RimWorld;
using RimWorld.BaseGen;
using Verse;

namespace Helodrace
{
    /// <summary>
    /// Makes a faction's settlement maps bigger and better defended than the base game's (Docs/HighFaction_Contact.md,
    /// "베세니카 정착지"). Read by <see cref="Patch_SettlementDefense"/> when a settlement of the faction is generated.
    /// </summary>
    public class SettlementDefenseExtension : DefModExtension
    {
        /// <summary>Cells added to each side of the base area (the base game picks 34-38 cells square).</summary>
        public int baseExpansion;
        /// <summary>Points for the defending pawn group (base game: 1150-1600).</summary>
        public FloatRange pawnPoints = new FloatRange(1150f, 1600f);
        /// <summary>Width of the outer defence ring, cells.</summary>
        public int edgeDefenseWidth = -1;
        public IntRange edgeDefenseTurrets = new IntRange(-1, -1);
        public IntRange edgeDefenseMortars = new IntRange(-1, -1);

        public override System.Collections.Generic.IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors())
            {
                yield return error;
            }

            if (baseExpansion < 0 || pawnPoints.min <= 0f || pawnPoints.max < pawnPoints.min)
            {
                yield return "SettlementDefenseExtension needs baseExpansion >= 0 and a positive pawnPoints range";
            }
        }
    }

    [HarmonyPatch(typeof(SymbolResolver_Settlement), nameof(SymbolResolver_Settlement.Resolve))]
    public static class Patch_SettlementDefense
    {
        [HarmonyPrefix]
        public static void Prefix(ref ResolveParams rp)
        {
            SettlementDefenseExtension extension = rp.faction?.def?.GetModExtension<SettlementDefenseExtension>();
            Map map = BaseGen.globalSettings.map;
            if (extension == null || map == null)
            {
                return;
            }

            if (extension.baseExpansion > 0)
            {
                rp.rect = rp.rect.ExpandedBy(extension.baseExpansion).ClipInsideMap(map);
            }

            rp.settlementPawnGroupPoints ??= extension.pawnPoints.RandomInRange;
            if (extension.edgeDefenseWidth >= 0)
            {
                rp.edgeDefenseWidth ??= extension.edgeDefenseWidth;
            }

            if (extension.edgeDefenseTurrets.min >= 0)
            {
                rp.edgeDefenseTurretsCount ??= extension.edgeDefenseTurrets.RandomInRange;
            }

            if (extension.edgeDefenseMortars.min >= 0)
            {
                rp.edgeDefenseMortarsCount ??= extension.edgeDefenseMortars.RandomInRange;
            }
        }
    }
}
