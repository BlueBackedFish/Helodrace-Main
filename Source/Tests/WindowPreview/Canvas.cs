using System;
using System.Collections.Generic;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using UnityEngine;
using UnityStubs.Gui;
using GColor = System.Drawing.Color;

namespace Helodrace.Tests.WindowPreview;

// GUI backend that paints into a bitmap, so that the real Verse and engine GUI code runs without a game window.
// Lettering uses Windows fonts of the game's sizes: widths are close to the game's, not identical.
internal sealed class Canvas : IGuiBackend, IDisposable
{
    internal static readonly Dictionary<Texture, System.Drawing.Bitmap> Pictures = new(ReferenceEqualityComparer.Instance);
    private readonly System.Drawing.Bitmap bitmap;
    private readonly System.Drawing.Graphics graphics;
    private readonly Stack<(Vector2 origin, Rect clip)> groups = new();
    private Vector2 origin;
    private Rect clip;
    internal Vector2 Mouse;

    internal Canvas(int width, int height)
    {
        bitmap = new System.Drawing.Bitmap(width, height, PixelFormat.Format32bppArgb);
        graphics = System.Drawing.Graphics.FromImage(bitmap);
        graphics.Clear(GColor.FromArgb(70, 66, 58));
        graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        graphics.InterpolationMode = InterpolationMode.HighQualityBilinear;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        clip = new Rect(0, 0, width, height);
    }

    internal bool Paint => Event.current?.rawType == EventType.Repaint;
    internal void Save(string path) => bitmap.Save(path, ImageFormat.Png);
    public void Dispose() { graphics.Dispose(); bitmap.Dispose(); }

    private void SyncMouse()
    {
        if (Event.current != null) Event.current.mousePosition = Mouse - origin;
    }

    private void Push(Vector2 newOrigin, Rect local)
    {
        groups.Push((origin, clip));
        float x = Math.Max(clip.x, origin.x + local.x), y = Math.Max(clip.y, origin.y + local.y);
        float r = Math.Min(clip.xMax, origin.x + local.xMax), b = Math.Min(clip.yMax, origin.y + local.yMax);
        clip = new Rect(x, y, Math.Max(0, r - x), Math.Max(0, b - y));
        origin = newOrigin;
        SyncMouse();
    }

    private static GColor ToColor(Color c) => GColor.FromArgb(B(c.a), B(c.r), B(c.g), B(c.b));
    private static int B(float v) => (int)Math.Clamp(v * 255f + 0.5f, 0, 255);
    private System.Drawing.RectangleF Abs(Rect r) => new(origin.x + r.x, origin.y + r.y, r.width, r.height);
    private Matrix turned;
    private void SetClip()
    {
        // The clip stays upright under a rotated picture, as in the game.
        graphics.ResetTransform();
        graphics.SetClip(new System.Drawing.RectangleF(clip.x, clip.y, clip.width, clip.height));
        if (turned != null) graphics.Transform = turned;
    }

    public bool MouseOutsideHitClip => !clip.Contains(Mouse);
    public int GroupCount => groups.Count;
    public bool InlineControlsObscured => false;
    public void PushGroup(Rect rect) => Push(origin + new Vector2(rect.x, rect.y), rect);
    public void PushScrollView(Rect clipRect, Vector2 contentOffset) => Push(origin + contentOffset, clipRect);
    public void PopGroup() { (origin, clip) = groups.Pop(); SyncMouse(); }
    public void GetGroup(int index, out Rect rect, out Vector2 contentOrigin) { rect = clip; contentOrigin = origin; }
    public void BeginWindowContent(Rect windowRect) { }
    public void EndWindowContent() { }
    public void PushClipRect(Rect rect) => Push(origin, rect);
    public void PopClipRect() => PopGroup();
    public void SetMatrix(Matrix4x4 matrix)
    {
        turned?.Dispose();
        turned = matrix == Matrix4x4.identity ? null : new Matrix(matrix.m00, matrix.m10, matrix.m01, matrix.m11, matrix.m03, matrix.m13);
    }
    public void ActiveRenderTextureChanged(RenderTexture active) { }
    public void SetTextLanguage(string languageFolderName) { }
    public Vector2 ScreenToGuiPoint(Vector2 p) => p - origin;
    public Vector2 GuiToScreenPoint(Vector2 p) => p + origin;
    public Vector2 GuiToDevicePoint(Vector2 p) => p + origin;

    // ---- Text

    private static readonly Dictionary<(int, FontStyle), System.Drawing.Font> Fonts = new();
    private static System.Drawing.Font Font(float size, FontStyle style)
    {
        int px = Math.Max(1, (int)Math.Round(size <= 0 ? 14 : size));
        if (!Fonts.TryGetValue((px, style), out var font))
        {
            var drawn = style == FontStyle.Bold ? System.Drawing.FontStyle.Bold : style == FontStyle.Italic ? System.Drawing.FontStyle.Italic : System.Drawing.FontStyle.Regular;
            Fonts[(px, style)] = font = new System.Drawing.Font("Malgun Gothic", px * 0.93f, drawn, System.Drawing.GraphicsUnit.Pixel);
        }
        return font;
    }

    private static readonly System.Drawing.StringFormat Format = new(System.Drawing.StringFormat.GenericTypographic)
    { FormatFlags = System.Drawing.StringFormatFlags.MeasureTrailingSpaces | System.Drawing.StringFormatFlags.NoClip };
    private static float LineHeight(float size) => (float)Math.Round((size <= 0 ? 14 : size) * 1.17f);

    private float Width(string text, float size, FontStyle style) => text.Length == 0 ? 0 : graphics.MeasureString(text, Font(size, style), 100000, Format).Width;

    private List<string> Lines(string text, float size, FontStyle style, float wrap)
    {
        var lines = new List<string>();
        foreach (string paragraph in System.Text.RegularExpressions.Regex.Replace(text ?? "", "<[^>]+>", "").Split('\n'))
        {
            if (wrap <= 0 || Width(paragraph, size, style) <= wrap) { lines.Add(paragraph); continue; }
            string line = "";
            foreach (string word in paragraph.Split(' '))
            {
                string next = line.Length == 0 ? word : line + " " + word;
                if (line.Length > 0 && Width(next, size, style) > wrap) { lines.Add(line); line = word; }
                else line = next;
            }
            lines.Add(line);
        }
        return lines;
    }

    public Vector2 MeasureText(int fontIndex, float fontSize, FontStyle fontStyle, string text, float wrapWidth, bool richText = true)
    {
        List<string> lines = Lines(text, fontSize, fontStyle, wrapWidth);
        float width = 0;
        foreach (string line in lines) width = Math.Max(width, Width(line, fontSize, fontStyle));
        return new Vector2((float)Math.Ceiling(width), lines.Count * LineHeight(fontSize));
    }

    public float LineSpacing(int fontIndex, float fontSize) => LineHeight(fontSize);
    public void FontMetrics(int fontIndex, out float importSize, out float ascent, out float lineSpacing) { importSize = 14; ascent = 13; lineSpacing = 16; }
    public int RegisterFont(string name, byte[] fontData, float importSize, int renderingMode) => 0;
    public void UnregisterFont(int fontIndex) { }
    public int TextIndexAt(int f, float s, FontStyle st, string text, float w, Vector2 local, bool richText = true) => text?.Length ?? 0;
    public Vector2 TextCursorPos(int f, float s, FontStyle st, string text, float w, int index, out float lineHeight, bool richText = true) { lineHeight = LineHeight(s); return default; }
    public void TextSelectionRects(int f, float s, FontStyle st, string text, float w, int from, int to, List<Rect> rects, bool richText = true) { }

    // Text that ran out of its box, by the text itself.
    internal readonly HashSet<string> Overflow = new();

    public void DrawText(Rect rect, string text, int fontIndex, float fontSize, FontStyle fontStyle, TextAnchor anchor, bool wordWrap, Color color, Rect clipRect = default, bool richText = true)
    {
        if (!Paint || string.IsNullOrEmpty(text)) return;
        List<string> lines = Lines(text, fontSize, fontStyle, wordWrap ? rect.width : 0);
        float lineHeight = LineHeight(fontSize), height = lines.Count * lineHeight;
        int row = (int)anchor / 3, column = (int)anchor % 3;
        float y = rect.y + (row == 0 ? 0 : row == 1 ? (rect.height - height) / 2 : rect.height - height);
        if (height > rect.height + 8) Overflow.Add($"height {height:0}>{rect.height:0}: {text}");
        SetClip();
        using var brush = new System.Drawing.SolidBrush(ToColor(color));
        foreach (string line in lines)
        {
            float width = Width(line, fontSize, fontStyle);
            if (width > rect.width + 2) Overflow.Add($"width {width:0}>{rect.width:0}: {line}");
            float x = rect.x + (column == 0 ? 0 : column == 1 ? (rect.width - width) / 2 : rect.width - width);
            graphics.DrawString(line, Font(fontSize, fontStyle), brush, origin.x + (float)Math.Round(x), origin.y + (float)Math.Round(y) - 1, Format);
            y += lineHeight;
        }
    }

    // ---- Pictures

    public void FillRect(Rect rect, Color color)
    {
        if (!Paint) return;
        SetClip();
        using var brush = new System.Drawing.SolidBrush(ToColor(color));
        graphics.FillRectangle(brush, Abs(rect));
    }

    public void FillRectRounded(Rect rect, Color color, float rounding) => FillRect(rect, color);

    public void DrawTexture(Rect rect, Texture image, ScaleMode scaleMode, Color color) => Draw(rect, image, new Rect(0, 0, 1, 1), color);
    public void DrawTextureWithTexCoords(Rect rect, Texture image, Rect uv, Color color) => Draw(rect, image, uv, color);
    public void DrawTextureWithMaterial(Rect rect, Texture image, Rect uv, Color color, UnityEngine.Material material, Waylith.Rendering.Material passMaterial) => Draw(rect, image, uv, color);

    private void Draw(Rect rect, Texture image, Rect uv, Color color)
    {
        if (!Paint || rect.width <= 0 || rect.height <= 0) return;
        if (image is null || !Pictures.TryGetValue(image, out var picture)) return;
        SetClip();
        using var attributes = new ImageAttributes();
        attributes.SetColorMatrix(new ColorMatrix { Matrix00 = color.r, Matrix11 = color.g, Matrix22 = color.b, Matrix33 = color.a });
        attributes.SetWrapMode(System.Drawing.Drawing2D.WrapMode.TileFlipXY);
        var target = Abs(rect);
        var points = new[] { target.Location, new System.Drawing.PointF(target.Right, target.Top), new System.Drawing.PointF(target.Left, target.Bottom) };
        if (uv.width < 0)
        {
            uv = new Rect(uv.x + uv.width, uv.y, -uv.width, uv.height);
            points = new[] { new System.Drawing.PointF(target.Right, target.Top), target.Location, new System.Drawing.PointF(target.Right, target.Bottom) };
        }
        var source = new System.Drawing.RectangleF(uv.x * picture.Width, (1 - uv.y - uv.height) * picture.Height, uv.width * picture.Width, uv.height * picture.Height);
        graphics.DrawImage(picture, points, source, System.Drawing.GraphicsUnit.Pixel, attributes);
    }

    public void DrawTextureQuad(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, Texture image, Color color)
    {
        if (!Paint) return;
        if (image is not null && Pictures.TryGetValue(image, out var picture))
        {
            SetClip();
            graphics.DrawImage(picture, new[] { P(p0), P(p1), P(p3) });
            return;
        }
        SetClip();
        using var brush = new System.Drawing.SolidBrush(ToColor(color));
        graphics.FillPolygon(brush, new[] { P(p0), P(p1), P(p2), P(p3) });
    }

    private System.Drawing.PointF P(Vector2 p) => new(origin.x + p.x, origin.y + p.y);
    public void DrawPrimitives(int mode, ReadOnlySpan<GuiVertex> vertices, Texture texture, bool screenSpace) { }

    internal void Line(Vector2 a, Vector2 b, Color color, float width)
    {
        if (!Paint) return;
        SetClip();
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new System.Drawing.Pen(ToColor(color), width);
        graphics.DrawLine(pen, P(a), P(b));
        graphics.SmoothingMode = SmoothingMode.None;
    }

    internal static Texture2D Load(string file)
    {
        System.Drawing.Bitmap picture;
        using (var stream = File.OpenRead(file)) picture = new System.Drawing.Bitmap(System.Drawing.Image.FromStream(stream));
        var texture = new Texture2D(picture.Width, picture.Height);
        Pictures[texture] = picture;
        return texture;
    }
}
