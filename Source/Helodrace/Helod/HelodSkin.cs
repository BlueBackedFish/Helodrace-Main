using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Helodrace
{
    // Marks a Helod skin gene. An empty folder keeps the default painted textures.
    public sealed class HelodSkinExtension : DefModExtension
    {
        public string folder;
        /// <summary>
        /// The skin's tone as painted on its body textures, for things drawn as plain tinted shapes (hands drawn by other
        /// mods). The pawn's skin color itself stays white so the painted textures are not tinted.
        /// </summary>
        public Color handColor = HelodSkin.FairTone;
    }

    public sealed class HelodSkinWeight
    {
        public GeneDef gene;
        public float weight = 1f;
    }

    // Per-lineage skin distribution used when a generated Helod has no inherited skin gene.
    public sealed class HelodXenotypeSkinExtension : DefModExtension
    {
        public List<HelodSkinWeight> skins = new List<HelodSkinWeight>();
    }

    public sealed class Gene_HelodSkin : Gene
    {
        public override void PostAdd()
        {
            base.PostAdd();
            pawn?.Drawer?.renderer?.SetAllGraphicsDirty();
        }

        public override void PostRemove()
        {
            base.PostRemove();
            pawn?.Drawer?.renderer?.SetAllGraphicsDirty();
        }
    }

    public static class HelodSkin
    {
        public const string Root = "Helod/Skins/";
        public const string GhoulFolder = "Ghoul";
        private static List<GeneDef> genes;
        private static readonly Dictionary<string, bool> Exists = new Dictionary<string, bool>();

        public static List<GeneDef> Genes
        {
            get
            {
                if (genes == null)
                {
                    genes = new List<GeneDef>();
                    foreach (GeneDef def in DefDatabase<GeneDef>.AllDefsListForReading)
                        if (def.HasModExtension<HelodSkinExtension>()) genes.Add(def);
                }
                return genes;
            }
        }

        public static bool IsSkinGene(GeneDef def) => def != null && def.HasModExtension<HelodSkinExtension>();

        /// <summary>The default painted skin (fair), as sampled from the default body textures.</summary>
        public static readonly Color FairTone = new Color(0.976f, 0.812f, 0.753f);
        /// <summary>The grey of the ghoul skin textures.</summary>
        public static readonly Color GhoulTone = new Color(0.79f, 0.79f, 0.79f);

        /// <summary>The tone of the pawn's painted skin: its skin gene's, or the default fair skin.</summary>
        public static Color Tone(Pawn pawn)
        {
            if (pawn == null) return FairTone;
            if (pawn.IsGhoul) return GhoulTone;
            return ActiveGene(pawn)?.GetModExtension<HelodSkinExtension>().handColor ?? FairTone;
        }

        public static GeneDef ActiveGene(Pawn pawn)
        {
            if (pawn?.genes == null) return null;
            var list = Genes;
            for (int i = 0; i < list.Count; i++)
                if (pawn.genes.HasActiveGene(list[i])) return list[i];
            return null;
        }

        // The legacy adult body has no skin sets; Big is the variant frame that fits
        // inside its silhouette most closely, so skinned adults use it instead.
        public const string LegacyAdultBody = "Naked_Female";
        public const string LegacyAdultSkinFrame = "Naked_Female_Big";

        public static string SkinFolder(Pawn pawn)
        {
            if (pawn == null) return null;
            if (pawn.IsGhoul) return GhoulFolder;
            string folder = ActiveGene(pawn)?.GetModExtension<HelodSkinExtension>().folder;
            return string.IsNullOrEmpty(folder) ? null : folder;
        }

        private static string Name(string path)
        {
            int slash = path.LastIndexOf('/');
            return slash >= 0 ? path.Substring(slash + 1) : path;
        }

        private static string SkinBodyName(string defaultBodyPath)
        {
            string name = Name(defaultBodyPath);
            return name == LegacyAdultBody ? LegacyAdultSkinFrame : name;
        }

        private static bool TextureExists(string path)
        {
            if (!Exists.TryGetValue(path, out bool found))
            {
                found = ContentFinder<Texture2D>.Get(path + "_south", false) != null;
                Exists[path] = found;
            }
            return found;
        }

        // Skin applies only when the current body frame has that skin painted, so the
        // head never changes tone without the body.
        public static string ActiveFolder(Pawn pawn, string defaultBodyPath)
        {
            string folder = SkinFolder(pawn);
            if (folder == null) return null;
            return TextureExists(Root + folder + "/Bodies/" + SkinBodyName(defaultBodyPath)) ? folder : null;
        }

        public static string BodyPath(Pawn pawn, string defaultBodyPath)
        {
            string folder = ActiveFolder(pawn, defaultBodyPath);
            return folder == null ? defaultBodyPath : Root + folder + "/Bodies/" + SkinBodyName(defaultBodyPath);
        }

        // Returns null when the skin has no matching head; the caller keeps the default head.
        public static string HeadPath(Pawn pawn, string headGraphicPath, bool baby)
        {
            string folder = ActiveFolder(pawn, HelodRendering.DefaultBodyPath(pawn));
            if (folder == null) return null;
            string path = Root + folder + "/Heads/" + (baby ? "Baby/" : "") + Name(headGraphicPath);
            return TextureExists(path) ? path : null;
        }

        public static GeneDef Choose(XenotypeDef xenotype)
        {
            List<HelodSkinWeight> weights = xenotype?.GetModExtension<HelodXenotypeSkinExtension>()?.skins;
            if (weights.NullOrEmpty()) weights = HelodRace.Settings?.skinWeights;
            if (weights.NullOrEmpty()) return null;
            return weights.RandomElementByWeight(w => w.weight).gene;
        }
    }

    // Adds one lineage-weighted skin gene to generated Helods that did not inherit one.
    [HarmonyPatch(typeof(PawnGenerator), "GenerateGenes")]
    public static class Patch_HelodSkinGeneration
    {
        public static void Postfix(Pawn pawn, XenotypeDef xenotype)
        {
            if (pawn?.genes == null || !HelodRace.IsHelod(pawn)) return;
            foreach (Gene gene in pawn.genes.GenesListForReading)
                if (HelodSkin.IsSkinGene(gene.def)) return;
            GeneDef skin = HelodSkin.Choose(xenotype);
            if (skin != null) pawn.genes.AddGene(skin, false);
        }
    }

    // Children take exactly one parent's skin gene instead of none or both.
    [HarmonyPatch(typeof(PregnancyUtility), nameof(PregnancyUtility.GetInheritedGenes),
        new[] { typeof(Pawn), typeof(Pawn), typeof(bool) }, new[] { ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Out })]
    public static class Patch_HelodSkinInheritance
    {
        public static void Postfix(Pawn father, Pawn mother, bool success, List<GeneDef> __result)
        {
            if (!success || __result == null) return;
            __result.RemoveAll(HelodSkin.IsSkinGene);
            GeneDef fatherSkin = ParentSkin(father), motherSkin = ParentSkin(mother);
            GeneDef skin = fatherSkin == null ? motherSkin
                : motherSkin == null ? fatherSkin
                : Rand.Bool ? fatherSkin : motherSkin;
            if (skin != null) __result.Add(skin);
        }

        private static GeneDef ParentSkin(Pawn pawn)
        {
            if (pawn?.genes == null) return null;
            foreach (Gene gene in pawn.genes.Endogenes)
                if (HelodSkin.IsSkinGene(gene.def) && !gene.Overridden) return gene.def;
            return null;
        }
    }
}
