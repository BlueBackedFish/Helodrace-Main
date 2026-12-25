using System.Collections.Generic;
using System.Linq;
using Helodrace.ModernWar.ModularGraph;
using Verse;
namespace Helodrace.Tests.ModularGraph;
public sealed partial class Checks
{
    // Telescopes and their mounts meet at two tube sizes, whatever rifle either was drawn for.
    void ScopeChecks()
    {
        const string wide = "scope_tube_30mm", narrow = "scope_tube_1in";
        List<GraphWeaponPartDef> all = DefDatabase<GraphWeaponPartDef>.AllDefsListForReading;
        List<GraphWeaponPartDef> Scopes(string size) => all.Where(p => p.parents.Any(l => l.type == size)).ToList();
        List<GraphWeaponPartDef> Mounts(string size) => all.Where(p => p.sockets.Any(s => s.type == size)).ToList();
        string Names(IEnumerable<GraphWeaponPartDef> parts) => string.Join(", ", parts.Select(p => p.defName));
        Check(Scopes(wide).Count == 5 && Mounts(wide).Count == 5 && Scopes(narrow).Count == 1 && Mounts(narrow).Count == 1
              && Scopes(wide).Concat(Scopes(narrow)).All(p => p.shared && p.slot == "optic" && p.PositionLink?.body != null),
            $"30 mm: {Names(Scopes(wide))} on {Names(Mounts(wide))}; 1 inch: {Names(Scopes(narrow))} on {Names(Mounts(narrow))}");

        int fitted = 0;
        var wrong = new List<string>();
        foreach (GraphWeaponFrameDef frame in DefDatabase<GraphWeaponFrameDef>.AllDefs)
            foreach (GraphWeaponPartDef mount in Mounts(wide).Where(frame.AvailableParts.Contains))
            {
                List<GraphWeaponPartDef> with = GraphWeaponAssembly.Install(frame.defaultParts.ToList(), mount, out _, out _);
                if (with == null) continue;
                foreach (GraphWeaponPartDef scope in Scopes(wide))
                {
                    List<GraphWeaponPartDef> next = GraphWeaponAssembly.Install(with, scope, out _, out _);
                    GraphWeaponAssembly solved = next == null ? null : GraphWeaponAssembly.Solve(next);
                    GraphPartNode sight = solved?.NodeFor(scope);
                    if (sight?.supported != true || sight.PositionLink.provider.def != mount || !frame.AvailableParts.Contains(scope))
                        wrong.Add(frame.defName + " " + mount.defName + " " + scope.defName);
                    else fitted++;
                }
                if (Scopes(narrow).Any(scope => GraphWeaponAssembly.Install(with, scope, out _, out _) != null)) wrong.Add(frame.defName + " " + mount.defName + " takes a 1-inch tube");
            }
        Check(wrong.Count == 0 && fitted > 30, $"Every 30 mm telescope sits in every 30 mm mount a rifle takes, and no 1-inch one does ({fitted} fitted; {string.Join("; ", wrong.Take(6))})");

        // The rings keep the room free that the telescope in them needs over the rail.
        GraphWeaponPartDef rings = Part("HDG_AR15_ScopeMount_30Low"), vudu = Part("HDG_AR15_Optic_Vudu");
        List<GraphWeaponPartDef> parts = GraphWeaponAssembly.Install(Def<GraphWeaponFrameDef>("HDG_Frame_AR15_MK18").defaultParts.ToList(), rings, out _, out _);
        GraphWeaponAssembly.Solve(parts.Where(p => p.slot != "optic")).NodeFor(rings).CurrentBodyRange(out float from, out float to);
        GraphWeaponAssembly.Solve(GraphWeaponAssembly.Install(parts, vudu, out _, out _)).NodeFor(rings).CurrentBodyRange(out float from2, out float to2);
        Check(System.Math.Abs(to - from - 212f) < 1f && System.Math.Abs(to2 - from2 - 652f) < 1f, $"Bare rings take {to - from:0} px along the rail, {to2 - from2:0} px with the telescope in them");
        Check(GraphWeaponAssembly.Install(Def<GraphWeaponFrameDef>("HDG_Frame_AR15_MK18").defaultParts.ToList(), vudu, out _, out _) == null, "A telescope needs rings to sit in");
    }
}
