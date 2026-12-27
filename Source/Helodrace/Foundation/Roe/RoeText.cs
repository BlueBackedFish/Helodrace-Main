using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using Verse;

namespace Helodrace.Foundation.Roe
{
    /// <summary>Wording shared by the letter, the messages and the report.</summary>
    internal static class RoeText
    {
        internal static string Kind(RoeViolationKind kind) => ("HD_Roe_Kind_" + kind).Translate();
        internal static string Level(RoeForceLevel level) => ("HD_Roe_Level_" + level).Translate();
        internal static string Harm(RoeHarm harm) => ("HD_Roe_Harm_" + harm).Translate();
        internal static string Status(RoePersonStatus status) => ("HD_Roe_Status_" + status).Translate();
        internal static string Owner(RoePropertyOwner owner) => ("HD_Roe_Owner_" + owner).Translate();
        internal static string Grade(RoeGrade grade) => ("HD_Roe_Grade_" + grade).Translate();
        internal static string Silver(float value) => "HD_Roe_Silver".Translate(value.ToString("N0"));

        /// <summary>The rules in force, one line each.</summary>
        internal static string Summary(RulesOfEngagementDef rules)
        {
            var text = new StringBuilder();
            if (rules.fireLine != null) Line(text, "HD_Roe_Rule_FireLine".Translate());
            if (rules.force != null)
            {
                if (rules.force.maxLevel < RoeForceLevel.Strategic) Line(text, "HD_Roe_Rule_MaxLevel".Translate(Level(rules.force.maxLevel)));
                if (rules.force.maxExplosives > 0)
                    Line(text, "HD_Roe_Rule_MaxExplosives".Translate(rules.force.maxExplosives, rules.force.explosiveWindowTicks.ToStringTicksToPeriod()));
                if (rules.force.forbidNonThreatFire) Line(text, "HD_Roe_Rule_NonThreat".Translate());
            }
            if (rules.weapons != null)
            {
                IEnumerable<string> banned = rules.weapons.categories.Cast<Def>().Concat(rules.weapons.weapons)
                    .Concat(rules.weapons.projectiles).Concat(rules.weapons.damageDefs).Select(def => def.LabelCap.ToString());
                string list = string.Join(", ", banned);
                if (!list.NullOrEmpty()) Line(text, "HD_Roe_Rule_Banned".Translate(list));
            }
            return text.ToString().TrimEnd();
        }

        private static void Line(StringBuilder text, string line) => text.Append("- ").AppendLine(line);
    }
}
