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

        internal static void ScheduleIfUnseen()
        {
            RaidSettings settings = HelodraceBase.Instance?.RaidOptions;
            if (settings == null || settings.lastSeenUpdateNotice == CurrentId)
            {
                return;
            }

            LongEventHandler.ExecuteWhenFinished(() =>
            {
                Find.WindowStack.Add(new Dialog_MessageBox(
                    "HD_UpdateNotice_Body".Translate(),
                    title: "HD_UpdateNotice_Title".Translate()));
                settings.lastSeenUpdateNotice = CurrentId;
                settings.Write();
            });
        }
    }
}
