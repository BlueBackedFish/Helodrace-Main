using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;
using Color = Waylith.Math.Color;
using Rect = Waylith.Math.Rect;
using Ui = Helodrace.IntranetUi;
using Vector2 = System.Numerics.Vector2;

namespace Helodrace.Foundation.Letterbox
{
    /// <summary>Shows one <see cref="LetterboxRequest"/>. Open it through <see cref="LetterboxScenes"/>.</summary>
    public sealed class Window_Letterbox : Window
    {
        private enum Phase : byte { Entering, Playing, Leaving }

        // Opening: the bars close in, the map goes dark behind them, then the picture comes up out of the dark.
        private const float BarsDone = 0.5f, DarkFrom = 0.12f, DarkDone = 0.55f;
        private const float LineFade = 0.25f;
        private const float ChoiceHeight = 34f, ChoiceGap = 6f;
        private static readonly Vector2 Breath = new Vector2(0f, 1.6f);

        private static readonly Color Ink = new Color(0.93f, 0.93f, 0.9f), SpeakerInk = new Color(0.93f, 0.76f, 0.45f), DimInk = new Color(0.62f, 0.62f, 0.6f);

        private readonly LetterboxRequest request;
        private readonly Queue<LetterboxRequest> waiting = new Queue<LetterboxRequest>();
        private readonly LetterboxSceneDef def;
        private readonly bool skippable;
        private readonly Pawn[] filled;
        private readonly List<LetterboxLine> lines;
        private readonly NamedArgument[] arguments;
        private readonly List<string> chosen = new List<string>();
        /// <summary>Layers and slots in drawing order; a slot is its index, a layer the complement of its index.</summary>
        private readonly int[] drawOrder;

        private Phase phase;
        private LetterboxEnd end = LetterboxEnd.Closed;
        private TimeSpeed speedBefore;
        private double lastFrame = -1;
        private float sceneTime, phaseTime, lineTime;
        private int line = -1;
        private string lineText, lineSpeaker;
        private float lineSeconds;

        internal Window_Letterbox(LetterboxRequest request)
        {
            this.request = request;
            def = request.Scene;
            skippable = request.Skippable ?? def.skippable;
            filled = request.FillSlots();
            arguments = Arguments();
            lines = (request.Lines ?? def.lines).Where(candidate => candidate.speaker == null || Playing(candidate.speaker) != null).ToList();
            drawOrder = Enumerable.Range(0, def.layers.Count).Select(i => ~i).Concat(Enumerable.Range(0, def.slots.Count))
                .OrderBy(i => i < 0 ? def.layers[~i].order : def.slots[i].order).ToArray();

            layer = WindowLayer.Super;
            forcePause = request.PauseGame ?? def.pauseGame;
            absorbInputAroundWindow = true;
            preventCameraMotion = true;
            // The scene and whom it reports to are not in the save.
            preventSave = true;
            doWindowBackground = false;
            drawShadow = false;
            soundAppear = soundClose = null;
            soundAmbient = def.ambientSound;
        }

        public override UnityEngine.Vector2 InitialSize => new UnityEngine.Vector2(UI.screenWidth, UI.screenHeight);
        protected override float Margin => 0f;

        internal void Enqueue(LetterboxRequest next) => waiting.Enqueue(next);

        // ---- Course of the scene ----------------------------------------------------------------------------------

        public override void PostOpen()
        {
            base.PostOpen();
            speedBefore = Find.TickManager.CurTimeSpeed;
        }

        public override void WindowUpdate()
        {
            base.WindowUpdate();
            double now = Waylith.Time.RealtimeSinceStartupAsDouble;
            // A hitch does not swallow a caption.
            float passed = lastFrame < 0 ? 0f : (float)Math.Min(0.1, now - lastFrame);
            lastFrame = now;
            sceneTime += passed;
            phaseTime += passed;
            lineTime += passed;

            if (phase == Phase.Entering && phaseTime >= def.enterSeconds)
            {
                Enter(Phase.Playing);
                Show(0);
            }
            else if (phase == Phase.Playing)
            {
                if (CurrentLine == null) { if (phaseTime >= def.duration) Leave(LetterboxEnd.Completed); }
                else if (CurrentLine.choices.Count == 0 && lineTime >= lineSeconds) GoOn(CurrentLine.next);
            }
            else if (phase == Phase.Leaving && phaseTime >= def.leaveSeconds)
            {
                Close(false);
            }
        }

        public override void PostClose()
        {
            base.PostClose();
            if (forcePause && Find.TickManager.CurTimeSpeed != speedBefore) Find.TickManager.CurTimeSpeed = speedBefore;
            try
            {
                request.OnFinished?.Invoke(new LetterboxResult(def, end, chosen));
            }
            catch (Exception exception)
            {
                Log.Error($"[Helodrace] Listener of letterbox scene {def.defName} failed: {exception}");
            }
            // The listener may have opened a scene of its own, which then goes first.
            while (waiting.Count > 0) LetterboxScenes.Open(waiting.Dequeue());
        }

        internal void Leave(LetterboxEnd how)
        {
            if (phase == Phase.Leaving) return;
            end = how;
            Enter(Phase.Leaving);
        }

        private void Enter(Phase next)
        {
            phase = next;
            phaseTime = 0f;
        }

        private LetterboxLine CurrentLine => line >= 0 && line < lines.Count ? lines[line] : null;

        private void Show(int index)
        {
            line = index;
            lineTime = 0f;
            if (CurrentLine is not { } current) return;
            lineText = Fill(current.text);
            lineSpeaker = current.speakerLabel.NullOrEmpty() ? Playing(current.speaker)?.LabelShortCap : Fill(current.speakerLabel);
            lineSeconds = current.seconds > 0f ? current.seconds : Math.Clamp(1.8f + lineText.Length * 0.065f, 2.5f, 10f);
        }

        private void GoOn(string next)
        {
            if (next == LetterboxLine.End) Show(lines.Count);
            else if (next == null) Show(line + 1);
            else
            {
                int target = lines.FindIndex(candidate => candidate.id == next);
                // The line may have been left out because its speaker is missing.
                Show(target >= 0 ? target : lines.Count);
            }
        }

        private void Choose(LetterboxChoice choice)
        {
            SoundDefOf.Click.PlayOneShotOnCamera();
            chosen.Add(choice.id);
            string next = choice.next ?? CurrentLine.next;
            try
            {
                choice.onChosen?.Invoke();
            }
            catch (Exception exception)
            {
                Log.Error($"[Helodrace] Choice {choice.id} of letterbox scene {def.defName} failed: {exception}");
            }
            // The choice itself may have closed the scene.
            if (phase == Phase.Playing) GoOn(next);
        }

        /// <summary>On to the next caption, or out when there is none left.</summary>
        private void Advance()
        {
            if (!skippable || phase != Phase.Playing || CurrentLine?.choices.Count > 0) return;
            if (CurrentLine == null) Leave(LetterboxEnd.Completed);
            else GoOn(CurrentLine.next);
        }

        /// <summary>Out of the scene, except that a question still ahead has to be answered.</summary>
        private void Skip()
        {
            if (!skippable || phase == Phase.Leaving) return;
            var passed = new HashSet<int>();
            if (phase == Phase.Entering)
            {
                Enter(Phase.Playing);
                Show(0);
            }
            while (CurrentLine is { } current && passed.Add(line))
            {
                if (current.choices.Count > 0) return;
                GoOn(current.next);
            }
            Leave(LetterboxEnd.Skipped);
        }

        // ---- Texts ------------------------------------------------------------------------------------------------

        private Pawn Playing(string role)
        {
            if (role == null) return null;
            for (int i = 0; i < filled.Length; i++)
                if (filled[i] != null && def.slots[i].role == role) return filled[i];
            return null;
        }

        private NamedArgument[] Arguments()
        {
            var list = new List<NamedArgument>(request.Arguments);
            foreach (string role in def.slots.Select(slot => slot.role).Where(role => role != null).Distinct())
                if (Playing(role) is { } pawn) list.Add(pawn.Named(role.ToUpperInvariant()));
            return list.ToArray();
        }

        private string Fill(string text) => arguments.Length == 0 ? text : text.Formatted(arguments).Resolve();

        // ---- Input ------------------------------------------------------------------------------------------------

        public override void OnCancelKeyPressed()
        {
            Skip();
            Event.current.Use();
        }

        public override void OnAcceptKeyPressed()
        {
            Advance();
            Event.current.Use();
        }

        private void HandleKeys()
        {
            Event current = Event.current;
            if (current.type != EventType.KeyDown) return;
            if (current.keyCode == KeyCode.Space) Advance();
            else if (phase == Phase.Playing && CurrentLine != null)
            {
                int number = current.keyCode - KeyCode.Alpha1;
                List<LetterboxChoice> choices = CurrentLine.choices;
                if (number >= 0 && number < Math.Min(9, choices.Count) && choices[number].disabledReason == null) Choose(choices[number]);
            }
            // Nothing behind the scene hears the keyboard.
            current.Use();
        }

        // ---- Drawing ----------------------------------------------------------------------------------------------

        public override void DoWindowContents(UnityEngine.Rect gameRect)
        {
            Rect screen = gameRect.ToNative();
            var stage = new LetterboxStage(screen.width, screen.height);
            // 0 is the map as it was, 1 the full scene.
            float open = phase == Phase.Entering ? phaseTime / def.enterSeconds : phase == Phase.Leaving ? 1f - phaseTime / def.leaveSeconds : 1f;

            if (Event.current.type == EventType.Repaint)
            {
                if (open >= DarkDone)
                {
                    Ui.Fill(screen, Color.black);
                    DrawPicture(stage);
                    Ui.Fill(stage.View, new Color(0f, 0f, 0f, 1f - LetterboxMotion.Between(open, DarkDone, 1f)));
                }
                else
                {
                    Ui.Fill(screen, new Color(0f, 0f, 0f, LetterboxMotion.Between(open, DarkFrom, DarkDone)));
                }
                float bar = stage.Bar * LetterboxMotion.Between(open, 0f, BarsDone);
                Ui.Fill(new Rect(0f, 0f, screen.width, bar), Color.black);
                Ui.Fill(new Rect(0f, screen.height - bar, screen.width, bar), Color.black);
            }

            if (phase == Phase.Playing && CurrentLine != null) DrawCaption(screen, stage);
            if (skippable && phase != Phase.Leaving) DrawSkip(screen, stage);
            HandleKeys();
            if (Event.current.type == EventType.MouseDown && Event.current.button == 0)
            {
                Advance();
                Event.current.Use();
            }
        }

        private void DrawPicture(LetterboxStage stage)
        {
            Vector2 cabin = LetterboxMotion.Cabin(def, sceneTime) * Prefs.ScreenShakeIntensity;
            Widgets.BeginGroup(stage.View.ToGame());
            try
            {
                foreach (int index in drawOrder)
                {
                    if (index < 0) DrawLayer(def.layers[~index], ~index, stage, cabin);
                    else if (filled[index] != null)
                    {
                        LetterboxPawnSlot slot = def.slots[index];
                        LetterboxPawnPainter.Draw(filled[index], slot, stage,
                            cabin * slot.sway + LetterboxMotion.Drift(Breath, 3.4f, sceneTime, index));
                    }
                }
            }
            finally
            {
                GUI.color = Color.white.ToGame();
                Widgets.EndGroup();
            }
        }

        private void DrawLayer(LetterboxLayer drawn, int index, LetterboxStage stage, Vector2 cabin)
        {
            Rect area = stage.Area(drawn.area.ToNative(), cabin * drawn.sway + LetterboxMotion.Drift(drawn.drift.ToNative(), drawn.driftPeriod, sceneTime, index));
            GUI.color = drawn.color;
            if (drawn.scroll == 0f)
            {
                GUI.DrawTexture(area.ToGame(), drawn.Texture);
                return;
            }
            float tile = (drawn.tileWidth > 0f ? drawn.tileWidth : drawn.area.width) * stage.Scale;
            float start = drawn.scroll * stage.Scale * sceneTime % tile;
            if (start > 0f) start -= tile;
            Widgets.BeginGroup(area.ToGame());
            for (float x = start; x < area.width; x += tile)
                GUI.DrawTexture(new Rect(x, 0f, tile, area.height).ToGame(), drawn.Texture);
            Widgets.EndGroup();
        }

        private void DrawCaption(Rect screen, LetterboxStage stage)
        {
            LetterboxLine current = CurrentLine;
            float width = Math.Min(stage.View.width * 0.72f, 980f), left = (screen.width - width) * 0.5f;
            GameFont font = stage.Bar >= 110f ? GameFont.Medium : GameFont.Small;
            float textHeight = Ui.Height(lineText, width, font), nameHeight = lineSpeaker == null ? 0f : 24f;
            float height = nameHeight + textHeight;
            // In the bar while it fits, else growing up into the picture.
            float top = height + 16f <= stage.Bar ? screen.height - stage.Bar + (stage.Bar - height) * 0.5f : screen.height - 10f - height;
            float alpha = current.choices.Count > 0 ? LetterboxMotion.Ease(lineTime / LineFade)
                : LetterboxMotion.Ease(Math.Min(lineTime, lineSeconds - lineTime) / LineFade);

            if (Event.current.type == EventType.Repaint)
            {
                float edge = screen.height - stage.Bar;
                if (top < edge) Ui.Fill(new Rect(left - 20f, top - 8f, width + 40f, edge - top + 8f), new Color(0f, 0f, 0f, 0.72f * alpha));
                if (lineSpeaker != null) Ui.Label(new Rect(left, top, width, nameHeight), lineSpeaker, Fade(SpeakerInk, alpha), GameFont.Small, TextAnchor.UpperCenter);
                Ui.Label(new Rect(left, top + nameHeight, width, textHeight + 2f), lineText, Fade(Ink, alpha), font, TextAnchor.UpperCenter);
            }

            int count = current.choices.Count;
            if (count == 0) return;
            float choiceWidth = Math.Min(width, 620f), block = count * (ChoiceHeight + ChoiceGap) - ChoiceGap;
            float y = Math.Min(top - 8f, screen.height - stage.Bar) - 14f - block;
            for (int i = 0; i < count; i++, y += ChoiceHeight + ChoiceGap)
                if (DrawChoice(new Rect((screen.width - choiceWidth) * 0.5f, y, choiceWidth, ChoiceHeight), i, current.choices[i], alpha)) return;
        }

        private bool DrawChoice(Rect rect, int index, LetterboxChoice choice, float alpha)
        {
            bool enabled = choice.disabledReason == null, over = Ui.Over(rect);
            Ui.Fill(rect, new Color(0.05f, 0.05f, 0.05f, (over && enabled ? 0.94f : 0.8f) * alpha));
            Ui.Fill(new Rect(rect.x, rect.y, 3f, rect.height), Fade(enabled ? SpeakerInk : DimInk, over && enabled ? alpha : 0.55f * alpha));
            Color ink = Fade(enabled ? Ink : DimInk, alpha);
            Ui.Label(new Rect(rect.x + 16f, rect.y, 24f, rect.height), (index + 1).ToString(), Fade(DimInk, alpha), GameFont.Small, TextAnchor.MiddleLeft);
            Ui.Line(new Rect(rect.x + 40f, rect.y, rect.width - 52f, rect.height), Fill(choice.label), ink);
            if (!enabled)
            {
                TooltipHandler.TipRegion(rect.ToGame(), choice.disabledReason);
                return false;
            }
            if (!Widgets.ButtonInvisible(rect.ToGame())) return false;
            Choose(choice);
            return true;
        }

        private void DrawSkip(Rect screen, LetterboxStage stage)
        {
            string label = "HD_Letterbox_Skip".Translate();
            float width = Ui.Width(label) + 24f;
            var rect = new Rect(screen.width - width - 14f, (stage.Bar - 30f) * 0.5f, width, 30f);
            float alpha = phase == Phase.Entering ? LetterboxMotion.Between(phaseTime / def.enterSeconds, BarsDone, 1f) : 1f;
            Ui.Label(rect, label, Fade(Ui.Over(rect) ? Ink : DimInk, alpha), GameFont.Small, TextAnchor.MiddleCenter, wrap: false);
            if (Widgets.ButtonInvisible(rect.ToGame())) Skip();
        }

        private static Color Fade(Color color, float alpha) => new Color(color.r, color.g, color.b, color.a * alpha);
    }
}
