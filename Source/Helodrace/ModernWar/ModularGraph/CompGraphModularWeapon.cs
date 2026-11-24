using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Helodrace.ModernWar.ModularGraph
{
    public sealed class CompProperties_GraphModularWeapon : CompProperties
    {
        public CompProperties_GraphModularWeapon() => compClass = typeof(CompGraphModularWeapon);
    }

    /// <summary>Stores the installed part graph and gas setting of an experimental rifle.</summary>
    public sealed class CompGraphModularWeapon : ThingComp
    {
        private List<GraphWeaponPartDef> parts = new List<GraphWeaponPartDef>();
        private float gasSetting = 1f;
        private GraphWeaponAssembly assembly;
        private GraphWeaponPerformance performance;

        public GraphWeaponFrameDef Frame => GraphWeaponFrameDef.For(parent.def);
        public IReadOnlyList<GraphWeaponPartDef> Parts => parts;

        public float GasSetting
        {
            get => gasSetting;
            set
            {
                gasSetting = Mathf.Clamp(value, GraphWeaponPerformance.MinGasSetting, GraphWeaponPerformance.MaxGasSetting);
                performance = null;
            }
        }

        public GraphWeaponAssembly Assembly => assembly ??= GraphWeaponAssembly.Solve(parts);

        public GraphWeaponPerformance Performance
            => performance ??= Frame == null ? null : GraphWeaponPerformance.Evaluate(Frame, Assembly, gasSetting);

        public void SetParts(List<GraphWeaponPartDef> next)
        {
            parts = next ?? new List<GraphWeaponPartDef>();
            assembly = null;
            performance = null;
        }

        public void ResetToFactory()
        {
            SetParts(Frame == null ? null : GraphWeaponAssembly.Prune(new List<GraphWeaponPartDef>(Frame.defaultParts), out _));
            GasSetting = 1f;
        }

        public override void PostPostMake()
        {
            base.PostPostMake();
            ResetToFactory();
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Collections.Look(ref parts, "graphParts", LookMode.Def);
            Scribe_Values.Look(ref gasSetting, "graphGasSetting", 1f);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                parts ??= new List<GraphWeaponPartDef>();
                parts.RemoveAll(part => part == null);
                assembly = null;
                performance = null;
            }
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetGizmosExtra()) yield return gizmo;
            if (Frame == null) yield break;
            yield return new Command_Action
            {
                defaultLabel = "HDG_Command_Modding".Translate(),
                defaultDesc = "HDG_Command_ModdingDesc".Translate(),
                icon = parent.def.uiIcon,
                action = () => Find.WindowStack.Add(new Dialog_GraphModularWeapon(this))
            };
        }

        public override string CompInspectStringExtra()
        {
            GraphWeaponPerformance stats = Performance;
            if (stats == null) return null;
            if (!stats.CanFire) return "HDG_Inspect_CannotFire".Translate();
            return "HDG_Inspect_Reliability".Translate(stats.RoundsPerStoppage >= 100000f
                ? "∞" : stats.RoundsPerStoppage.ToString("0"));
        }
    }
}
