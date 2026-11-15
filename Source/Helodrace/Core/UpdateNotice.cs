using HarmonyLib;
using Verse;

namespace Helodrace
{
    /// <summary>
    /// Shows the update notice once, on the first launch after the notice id changes.
    /// Bump <see cref="CurrentId"/> and the notice keys together when publishing an update with a notice.
    /// </summary>
    public static class UpdateNotice
    {
        public const string CurrentId = "2026-11-16-building-materials";

        // The window stack only exists once the main menu UI root is initialised,
        // so the notice is opened from UIRoot_Entry.Init rather than from mod startup.
        internal static void ShowIfUnseen()
        {
            RaidSettings settings = HelodraceBase.Instance?.RaidOptions;
            WindowStack windows = Find.WindowStack;
            if (settings == null || windows == null || settings.lastSeenUpdateNotice == CurrentId)
            {
                return;
            }

            windows.Add(new Dialog_MessageBox(
                "HD_UpdateNotice_Body".Translate(),
                title: "HD_UpdateNotice_Title".Translate()));
            settings.lastSeenUpdateNotice = CurrentId;
            settings.Write();
        }
    }

    [HarmonyPatch(typeof(UIRoot_Entry), nameof(UIRoot_Entry.Init))]
    public static class Patch_UIRootEntry_UpdateNotice
    {
        [HarmonyPostfix]
        public static void Postfix() => UpdateNotice.ShowIfUnseen();
    }
}
