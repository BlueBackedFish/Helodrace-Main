using System.Collections.Generic;
using System.Linq;
using Verse;

namespace Helodrace.Questlines
{
    /// <summary>Offers to replace the lost weapon or spent ammunition of a stopped trial.</summary>
    public sealed class ChoiceLetter_WeaponTrial : ChoiceLetter
    {
        public override bool CanShowInLetterStack => base.CanShowInLetterStack && Trial?.Stopped == true;

        private QuestPart_WeaponTrial Trial => quest?.PartsListForReading.OfType<QuestPart_WeaponTrial>().FirstOrDefault();

        public override IEnumerable<DiaOption> Choices
        {
            get
            {
                QuestPart_WeaponTrial trial = Trial;
                if (ArchivedOnly || trial == null)
                {
                    yield return Option_Close;
                    yield break;
                }

                foreach (DiaOption option in WeaponTrialResupply.Options(trial))
                {
                    yield return option;
                }

                yield return Option_ViewInQuestsTab(postpone: true);
                yield return Option_Postpone;
            }
        }
    }
}
