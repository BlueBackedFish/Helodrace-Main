using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Waylith.Math;
using Color = Waylith.Math.Color;
using Rect = Waylith.Math.Rect;
using Verse;

namespace Helodrace
{
    // Icons for the support window and the quick support buttons. They reuse
    // the textures of the things each service sends (shells, aircraft, the
    // helicopter, supplies) so no new art is needed; a missing texture falls
    // back to the generic attack icon.
    public static class SupportIcons
    {
        private const string HelicopterTexture = "Effects/Aircraft/MH60M/HD_MH60M_UI";
        private const string InfantryTexture = "Icons/HD_Icon_WW_Infantry";

        private static readonly Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>();

        public static Texture2D Fallback => TexCommand.Attack;

        public static Texture2D Texture(string path)
        {
            if (path.NullOrEmpty()) return null;
            if (!textures.TryGetValue(path, out Texture2D texture))
            {
                texture = ContentFinder<Texture2D>.Get(path, false);
                textures[path] = texture;
            }
            return texture;
        }

        public static Texture2D ThingIcon(ThingDef def)
        {
            Texture2D icon = def?.uiIcon;
            return icon == null || icon == BaseContent.BadTex ? null : icon;
        }

        public static Texture2D ThingIcon(string defName) => ThingIcon(DefDatabase<ThingDef>.GetNamedSilentFail(defName));

        public static Texture2D Aircraft(HelodCasAircraftKind aircraft)
            => Texture(HelodCasSupportUtility.AircraftTexture(aircraft)) ?? Fallback;

        public static Texture2D Guidance(HelodCasGuidanceMode guidance)
        {
            Texture2D icon;
            switch (guidance)
            {
                case HelodCasGuidanceMode.Flare: icon = ThingIcon("HD_Gun_M8FlareGun_Weapon"); break;
                case HelodCasGuidanceMode.Laser: icon = ThingIcon("HD_Apparel_IZLIDUltra"); break;
                default: icon = ThingIcon("HD_Apparel_SCR300_Radio"); break;
            }
            return icon ?? Fallback;
        }

        public static Texture2D Radio => ThingIcon("HD_Apparel_SCR300_Radio") ?? Fallback;

        public static Texture2D Service(HelodForwardBaseService service)
        {
            Texture2D icon;
            switch (service)
            {
                case HelodForwardBaseService.InfantryMortarSupport:
                case HelodForwardBaseService.Artillery105mmSupport:
                case HelodForwardBaseService.Artillery155mmSupport:
                    icon = Texture("Items/HD_M181mmMortar_Base");
                    break;
                case HelodForwardBaseService.InfantrySniperSupport:
                    icon = ThingIcon("HD_Gun_M1903A4_Weapon");
                    break;
                case HelodForwardBaseService.InfantryDeployment:
                    icon = Texture(InfantryTexture);
                    break;
                case HelodForwardBaseService.LogisticsFreshFood:
                    icon = ThingIcon(ThingDefOf.MealSimple);
                    break;
                case HelodForwardBaseService.LogisticsPreservedFood:
                    icon = ThingIcon(ThingDefOf.Pemmican);
                    break;
                case HelodForwardBaseService.LogisticsMedicalSupplies:
                    icon = ThingIcon(ThingDefOf.MedicineIndustrial);
                    break;
                case HelodForwardBaseService.LogisticsWeapons:
                    icon = ThingIcon("HD_Gun_M1Garand_Weapon");
                    break;
                case HelodForwardBaseService.CloseAirSupport:
                    icon = Texture("Icons/HD_Plane");
                    break;
                case HelodForwardBaseService.W48Support:
                    icon = ThingIcon("HD_155mmShell_W48Nuclear");
                    break;
                case HelodForwardBaseService.HimarsSupport:
                    icon = ThingIcon("HD_M31A2GMLRS_Proj");
                    break;
                case HelodForwardBaseService.HimarsAtacmsSupport:
                    icon = ThingIcon("HD_MGM168_Proj");
                    break;
                case HelodForwardBaseService.HimarsChemicalSupport:
                    icon = ThingIcon("HD_M135_Proj");
                    break;
                case HelodForwardBaseService.HelicopterQRF:
                case HelodForwardBaseService.HelicopterMedevac:
                    icon = Texture(HelicopterTexture);
                    break;
                default:
                    icon = null;
                    break;
            }
            return icon ?? Fallback;
        }

        // Draws an icon fitted in the rect, greyed out when the request cannot be sent.
        public static void Draw(Rect rect, Texture2D icon, bool enabled)
        {
            if (icon == null) return;
            UnityEngine.Color previous = GUI.color;
            if (!enabled) GUI.color = new Color(0.5f, 0.5f, 0.5f, 0.75f).ToGame();
            Widgets.DrawTextureFitted(rect.ToGame(), icon, 1f);
            GUI.color = previous;
        }
    }
}
