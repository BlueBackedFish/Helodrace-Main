using System.Collections.Generic;
using System.Linq;
using Verse;

namespace Helodrace.Questlines
{
    /// <summary>Tells that the samples are ready, and offers to have them collected.</summary>
    public sealed class ChoiceLetter_FrontierSamples : ChoiceLetter
    {
        private QuestPart_FrontierOilInspection Inspection => quest?.PartsListForReading.OfType<QuestPart_FrontierOilInspection>().FirstOrDefault();

        public override bool CanShowInLetterStack => base.CanShowInLetterStack && Inspection?.CollectLabel != null;

        public override IEnumerable<DiaOption> Choices
        {
            get
            {
                QuestPart_FrontierOilInspection inspection = Inspection;
                if (ArchivedOnly || inspection?.CollectLabel == null)
                {
                    yield return Option_Close;
                    yield break;
                }

                yield return new DiaOption(inspection.CollectLabel) { resolveTree = true, action = inspection.Collect };
                yield return Option_ViewInQuestsTab(postpone: true);
                yield return Option_Postpone;
            }
        }
    }
}
