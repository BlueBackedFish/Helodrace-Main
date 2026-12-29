using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Helodrace.Questlines
{
    /// <summary>
    /// What a quest asks for, apart from the words of the person who gives it. Each text holds one item per line. The quest
    /// tab shows it as a list under the quoted words, and the questline window in panels of its own.
    /// </summary>
    public sealed class QuestBrief
    {
        public string Client;
        public string Goals;
        public string Notes;
        public string Rewards;

        public static IEnumerable<string> Lines(string text) => text.NullOrEmpty() ? Enumerable.Empty<string>()
            : text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).Select(l => l.StartsWith("- ") ? l : "- " + l);

        public string Format()
        {
            List<string> blocks = new List<string>();
            void Block(string key, string text)
            {
                if (!text.NullOrEmpty())
                {
                    blocks.Add(key.Translate().Resolve() + "\n" + string.Join("\n", Lines(text)));
                }
            }

            Block("HD_QuestBrief_Client", Client);
            Block("HD_QuestBrief_Goals", Goals);
            Block("HD_QuestBrief_Notes", Notes);
            Block("HD_QuestBrief_Rewards", Rewards);
            return string.Join("\n\n", blocks);
        }

        /// <summary>The brief of a quest, or null when none of its parts has one.</summary>
        public static QuestBrief Of(Quest quest) =>
            quest?.PartsListForReading.OfType<IQuestBriefSource>().Select(p => p.Brief).FirstOrDefault(b => b != null);
    }

    public interface IQuestBriefSource
    {
        QuestBrief Brief { get; }
    }
}
