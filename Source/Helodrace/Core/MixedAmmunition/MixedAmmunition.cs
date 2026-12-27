using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Helodrace
{
    /// <summary>How the loading editor draws the belt or magazine; each feed looks like its real container.</summary>
    public enum MixedAmmoStyle
    {
        /// <summary>Metal-link belt fed from an ammunition can (M2HB). All belts are fed from Flat Dark Earth cans.</summary>
        AmmoCan,
        /// <summary>Woven cloth belt fed from a can (M1917).</summary>
        ClothBelt,
        /// <summary>Rigid metal feed strip pushed into the gun from the side (11 mm Hotchkiss).</summary>
        FeedStrip,
        /// <summary>20 mm belt in M14A2 links fed from an ammunition can (M167 VADS).</summary>
        CannonBelt,
        /// <summary>Remote weapon station can with a fire-control readout (CROWS).</summary>
        RemoteBox,
        /// <summary>Double-stack box magazine (rifles, submachine guns).</summary>
        BoxMagazine,
        /// <summary>Single-stack pistol magazine.</summary>
        PistolMagazine,
        /// <summary>Linked belt in a carried belt box (light machine guns).</summary>
        BeltBox,
    }

    /// <summary>One round type a belt or magazine can be loaded with.</summary>
    public sealed class MixedRoundOption
    {
        public ThingDef projectile;
        /// <summary>Cartridge this option was built from, or null.</summary>
        public ThingDef ammo;
        /// <summary>Service designation printed on the slot (M8 API, HEI-T). Designations are not translated.</summary>
        public string code;
        /// <summary>Single round, tip up, centred on a square canvas.</summary>
        public string texPath;
        /// <summary>Share of the canvas height the round fills, so rounds of one calibre share a slot height.</summary>
        public float texFill = 0.6f;
        /// <summary>All of these must be finished before the round can be loaded.</summary>
        public List<ResearchProjectDef> research = new List<ResearchProjectDef>();

        /// <summary>Share of the canvas height the editor's round copies fill (ArtSource/MixedAmmoUI/make_rounds.py).</summary>
        public const float EditorFill = 240f / 256f;

        private Texture2D texture;
        private float fill;
        private bool textureResolved;

        /// <summary>
        /// The editor's copy of the round (cropped, outlined and centred like every other round) when it exists,
        /// else the source texture drawn with <see cref="texFill"/>.
        /// </summary>
        public Texture2D Texture
        {
            get
            {
                Resolve();
                return texture;
            }
        }

        public float Fill
        {
            get
            {
                Resolve();
                return fill;
            }
        }

        private void Resolve()
        {
            if (textureResolved) return;
            textureResolved = true;
            fill = texFill;
            if (texPath.NullOrEmpty()) return;
            texture = ContentFinder<Texture2D>.Get("UI/MixedAmmo/Rounds/" + texPath.Substring(texPath.LastIndexOf('/') + 1), false);
            if (texture != null) fill = EditorFill;
            else texture = ContentFinder<Texture2D>.Get(texPath, false);
        }

        public ResearchProjectDef MissingResearch => research?.FirstOrDefault(project => project != null && !project.IsFinished);
        public string Code => code.NullOrEmpty() ? projectile?.LabelCap.ToString() ?? "?" : code;

        /// <summary>Option built from a modular weapon cartridge (HD_Ammunition_*).</summary>
        public static MixedRoundOption FromAmmunitionPart(ThingDef ammo)
        {
            ModernWar.CompProperties_ModularAmmunition props = ammo?.GetCompProperties<ModernWar.CompProperties_ModularAmmunition>();
            if (props?.projectileOverride == null) return null;
            return new MixedRoundOption
            {
                projectile = props.projectileOverride,
                ammo = ammo,
                code = ShortCode(props.ammunitionType),
                texPath = props.feedingRoundTexPath,
                texFill = 0.5f,
                research = props.requiredResearch?.ToList() ?? new List<ResearchProjectDef>(),
            };
        }

        /// <summary>"5.56 M855 (FMJ)" → "M855 (FMJ)": the calibre is the same for every slot.</summary>
        private static string ShortCode(string ammunitionType)
        {
            if (ammunitionType.NullOrEmpty()) return null;
            int space = ammunitionType.IndexOf(' ');
            return space > 0 && space < ammunitionType.Length - 1 ? ammunitionType.Substring(space + 1) : ammunitionType;
        }
    }

    /// <summary>
    /// Round types a turret gun's belt can hold and its factory loading. Placed on the gun ThingDef
    /// (turretGunDef). The firing building stores the player's loading in <see cref="CompMixedBelt"/>.
    /// </summary>
    public sealed class MixedBeltExtension : DefModExtension
    {
        public MixedAmmoStyle style = MixedAmmoStyle.AmmoCan;
        public int maxSlots = 10;
        public List<MixedRoundOption> rounds = new List<MixedRoundOption>();
        /// <summary>Modular weapon cartridges whose bullets this belt also takes (same calibre as the rifles).</summary>
        public List<ThingDef> ammunitionParts = new List<ThingDef>();
        /// <summary>Factory belt order, repeated. Its rounds can always be loaded.</summary>
        public List<ThingDef> defaultSequence = new List<ThingDef>();

        private List<MixedRoundOption> options;

        public IReadOnlyList<MixedRoundOption> Options
        {
            get
            {
                if (options != null) return options;
                options = new List<MixedRoundOption>(rounds);
                foreach (ThingDef part in ammunitionParts)
                {
                    MixedRoundOption option = MixedRoundOption.FromAmmunitionPart(part);
                    if (option != null && options.All(o => o.projectile != option.projectile)) options.Add(option);
                }
                // Factory rounds are issued with the gun.
                foreach (MixedRoundOption option in options)
                    if (defaultSequence.Contains(option.projectile)) option.research.Clear();
                return options;
            }
        }

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (rounds.Any(r => r?.projectile == null)) yield return "mixed belt round without projectile";
            if (defaultSequence.NullOrEmpty()) yield return "mixed belt needs a defaultSequence";
            else if (defaultSequence.Any(p => p == null || Options.All(o => o.projectile != p)))
                yield return "mixed belt defaultSequence lists a projectile that is not a round option";
            if (maxSlots < 1) yield return "mixed belt maxSlots must be positive";
        }
    }

    /// <summary>Something whose belt or magazine order the loading editor can change.</summary>
    public interface IMixedAmmoHolder
    {
        string EditorTitle { get; }
        MixedAmmoStyle Style { get; }
        int MaxSlots { get; }
        IReadOnlyList<MixedRoundOption> Options { get; }
        /// <summary>Order now in use (the custom one or the factory one).</summary>
        List<ThingDef> CurrentSequence { get; }
        List<ThingDef> DefaultSequence { get; }
        /// <summary>Position in the pattern of the next round to fire.</summary>
        int NextIndex { get; }
        void ApplySequence(List<ThingDef> sequence);
    }

    public static class MixedAmmoUtility
    {
        public static ThingDef At(List<ThingDef> sequence, int index)
        {
            if (sequence.NullOrEmpty()) return null;
            int count = sequence.Count;
            return sequence[((index % count) + count) % count];
        }

        public static MixedRoundOption Option(this IReadOnlyList<MixedRoundOption> options, ThingDef projectile)
        {
            if (options == null || projectile == null) return null;
            for (int i = 0; i < options.Count; i++)
                if (options[i].projectile == projectile) return options[i];
            return null;
        }

        /// <summary>"HEI-T / HEI / HEI / HEI / API".</summary>
        public static string Describe(IReadOnlyList<MixedRoundOption> options, List<ThingDef> sequence)
            => sequence.NullOrEmpty() ? string.Empty
                : string.Join(" / ", sequence.Select(p => options.Option(p)?.Code ?? p?.LabelCap.ToString() ?? "?"));

        public static bool SameSequence(List<ThingDef> a, List<ThingDef> b)
            => a != null && b != null && a.Count == b.Count && a.SequenceEqual(b);

        public static Command_Action EditCommand(IMixedAmmoHolder holder, string label, string description)
        {
            ThingDef next = At(holder.CurrentSequence, holder.NextIndex);
            return new Command_Action
            {
                defaultLabel = label,
                defaultDesc = description + "\n\n" + Describe(holder.Options, holder.CurrentSequence),
                icon = holder.Options.Option(next)?.Texture ?? BaseContent.BadTex,
                // The round fills only part of its square canvas.
                iconDrawScale = Math.Min(1.6f, 0.95f / Math.Max(0.3f, holder.Options.Option(next)?.Fill ?? 0.6f)),
                action = () => Find.WindowStack.Add(new Dialog_MixedAmmunition(holder)),
            };
        }
    }

    /// <summary>Saved custom order of one gun mounted on a turret.</summary>
    public sealed class MixedBeltLoad : IExposable
    {
        public ThingDef gun;
        public List<ThingDef> sequence = new List<ThingDef>();

        public void ExposeData()
        {
            Scribe_Defs.Look(ref gun, "gun");
            Scribe_Collections.Look(ref sequence, "sequence", LookMode.Def);
            if (Scribe.mode == LoadSaveMode.PostLoadInit) sequence?.RemoveAll(p => p == null);
        }
    }

    public sealed class CompProperties_MixedBelt : CompProperties
    {
        public CompProperties_MixedBelt() => compClass = typeof(CompMixedBelt);
    }

    /// <summary>
    /// The belt loaded into a turret: the player's order per mounted gun (CROWS swaps guns) and how far the
    /// belt has run. The position survives bursts and saves, so a five-round pattern keeps its rhythm
    /// across ten-round bursts and the next round is the one the editor marks.
    /// </summary>
    public sealed class CompMixedBelt : ThingComp, IMixedAmmoHolder
    {
        private List<MixedBeltLoad> loads = new List<MixedBeltLoad>();
        private int position;

        public ThingDef GunDef => (parent as Building_TurretGun)?.gun?.def;
        public MixedBeltExtension Extension => GunDef?.GetModExtension<MixedBeltExtension>();

        public List<ThingDef> SequenceFor(ThingDef gun)
        {
            MixedBeltExtension extension = gun?.GetModExtension<MixedBeltExtension>();
            if (extension == null) return null;
            MixedBeltLoad load = loads.FirstOrDefault(l => l.gun == gun);
            if (load != null && load.sequence.Count > 0 && load.sequence.All(p => extension.Options.Option(p) != null))
                return load.sequence;
            return extension.defaultSequence;
        }

        /// <summary>The next round of the belt for <paramref name="gun"/>, or null when it has no mixed belt.</summary>
        public ThingDef CurrentProjectile(ThingDef gun) => MixedAmmoUtility.At(SequenceFor(gun), position);

        public void NotifyShotFired() => position++;

        // ---- IMixedAmmoHolder ----
        public string EditorTitle => "HD_MixedAmmo_TitleTurret".Translate(GunDef?.LabelCap ?? parent.LabelShortCap);
        public MixedAmmoStyle Style => Extension?.style ?? MixedAmmoStyle.AmmoCan;
        public int MaxSlots => Extension?.maxSlots ?? 1;
        public IReadOnlyList<MixedRoundOption> Options => Extension?.Options ?? (IReadOnlyList<MixedRoundOption>)Array.Empty<MixedRoundOption>();
        public List<ThingDef> CurrentSequence => SequenceFor(GunDef) ?? new List<ThingDef>();
        public List<ThingDef> DefaultSequence => Extension?.defaultSequence ?? new List<ThingDef>();
        public int NextIndex => position;

        public void ApplySequence(List<ThingDef> sequence)
        {
            ThingDef gun = GunDef;
            if (gun == null) return;
            loads.RemoveAll(l => l.gun == gun);
            if (sequence != null && !MixedAmmoUtility.SameSequence(sequence, Extension?.defaultSequence))
                loads.Add(new MixedBeltLoad { gun = gun, sequence = new List<ThingDef>(sequence) });
            // A reloaded belt starts at its first round.
            position = 0;
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetGizmosExtra()) yield return gizmo;
            if (parent.Faction != Faction.OfPlayer || Extension == null || Options.Count < 2) yield break;
            yield return MixedAmmoUtility.EditCommand(this,
                "HD_MixedAmmo_CommandBelt".Translate(), "HD_MixedAmmo_CommandBeltDesc".Translate());
        }

        public override string CompInspectStringExtra()
        {
            if (Extension == null || Options.Count < 2) return null;
            return "HD_MixedAmmo_Inspect".Translate(MixedAmmoUtility.Describe(Options, CurrentSequence));
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Collections.Look(ref loads, "mixedBeltLoads", LookMode.Deep);
            Scribe_Values.Look(ref position, "mixedBeltPosition");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                loads ??= new List<MixedBeltLoad>();
                loads.RemoveAll(l => l?.gun == null || l.sequence.NullOrEmpty());
            }
        }
    }
}
