using System;
using System.Linq;
using System.Numerics;
using TabletopCasino.Core;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace TabletopCasino.World;

// 4 bytes per pixel: red, green, blue, opacity, with the colours already multiplied by the opacity.
public sealed class Picture(int width, int height)
{
    public readonly int Width = width, Height = height;
    public readonly byte[] Rgba = new byte[width * height * 4];
}

// The picture that is printed on the cloth and the wheel, see PrintPlan. BlackjackPicture has the one for blackjack.
public static partial class TablePicture
{
    private const int DefaultCharset = 1, SystemFont = 13; // from wingdi.h
    private const float Line = 5;

    private static readonly Vector3 Ivory = new(246, 240, 222), Gold = new(232, 196, 120), Red = new(170, 18, 26), Black = new(16, 16, 19);

    public static Picture Make(bool highRoller)
    {
        var pixels = new Picture(PrintPlan.Width, PrintPlan.Height);
        var letters = highRoller ? Gold : Ivory;
        foreach (var field in RouletteLayout.Fields)
        {
            var (left, top, right, bottom) = PrintPlan.Pixels(field.Area);
            var (x, y) = ((left + right) / 2, (top + bottom) / 2);
            var half = new Vector2(right - left, bottom - top) / 2;
            var zero = field.Text == "0";
            // The line around it, shared with its neighbours. Zero is round on the side of the wheel.
            Paint(pixels, x, y, half, p => MathF.Abs(Box(p, half, zero && p.X < 0 ? 68 : 0)) - Line / 2, Gold);
            // And a fine one inside it
            var inner = half - new Vector2(9);
            Paint(pixels, x, y, half, p => MathF.Abs(Box(p, inner, zero && p.X < 0 ? 60 : 0)) - 0.9f, Gold);
            var color = field.Color == FieldColor.Red ? Red : Black;
            if (field.Text is "RED" or "BLACK")
            {
                var size = half - new Vector2(26, 18);
                Paint(pixels, x, y, half, p => Diamond(p, size), color);
                foreach (var (inside, wide) in (ReadOnlySpan<(float, float)>)[(0, 2.6f), (10, 1.1f)])
                    Paint(pixels, x, y, half, p => MathF.Abs(Diamond(p, size) + inside) - wide, Gold);
            }
            else if (field.Color != FieldColor.Cloth)
            {
                var size = half - new Vector2(15, 18);
                Paint(pixels, x, y, half, p => Oval(p, size), color);
                foreach (var (inside, wide) in (ReadOnlySpan<(float, float)>)[(0, highRoller ? 2.8f : 2f), (8, 0.9f)])
                    Paint(pixels, x, y, half, p => MathF.Abs(Oval(p, size) + inside) - wide, Gold);
                Text(pixels, field.Text, x, y, (int)(size.X * 1.4f), 92, Ivory, false);
            }
            else if (field.Text == "2 to 1")
                Text(pixels, field.Text, x, y, bottom - top - 30, 74, letters, true);
            else
                Text(pixels, field.Text, x, y, right - left - 30, zero ? 110 : 80, letters, false);
        }
        Banner(pixels, highRoller ? "H I G H   R O L L E R" : "R O U L E T T E");
        for (var number = 0; number < 37; number++)
        {
            var (left, top) = PrintPlan.NumberPixels(number);
            Text(pixels, $"{number}", left + PrintPlan.NumberWide / 2, top + PrintPlan.NumberHigh / 2, PrintPlan.NumberWide - 10, 62, Ivory, false);
        }
        foreach (var (i, value) in Pile.Values.Index())
        {
            if (i >= Pile.FirstPlaque)
            {
                if (highRoller)
                    Plaque(pixels, i, Pile.Short(value));
                continue;
            }
            var (left, top) = PrintPlan.ChipPixels(i);
            Chip(pixels, left + PrintPlan.ChipSize / 2, top + PrintPlan.ChipSize / 2, i, Pile.Short(value));
        }
        return pixels;
    }

    // Words between two lines that end in diamonds
    private static void Banner(Picture pixels, string words)
    {
        var (left, top, right, bottom) = PrintPlan.BannerPixels;
        var (x, y) = ((left + right) / 2, (top + bottom) / 2);
        Text(pixels, words, x, y, 780, 84, Gold, false);
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            var line = new Vector2(150, 2);
            foreach (var (away, up) in (ReadOnlySpan<(int, int)>)[(590, -7), (590, 7)])
                Paint(pixels, x + side * away, y + up, line, p => Box(p, line, 0), Gold);
            foreach (var (away, size) in (ReadOnlySpan<(int, int)>)[(432, 11), (590, 17), (752, 11)])
                Paint(pixels, x + side * away, y, new Vector2(size), p => Diamond(p, new Vector2(size)), Gold);
        }
    }

    // The face of a chip: inlays at the edge with a card suit between them, then gold rings and pearls around the value
    private static void Chip(Picture pixels, int x, int y, int value, string text)
    {
        const float radius = PrintPlan.ChipSize / 2f;
        var (all, gold) = (new Vector2(radius - 8), value == TableShapes.GoldChip);
        var (body, line) = (TableShapes.ChipColors[value], gold ? new Vector3(70, 40, 8) : Gold);
        var letters = gold ? line : value == TableShapes.BlackChip ? Gold : Ivory;
        var deep = new Vector3(body.X, body.Y, body.Z) * 255 * (gold ? 0.85f : 0.62f);
        // Turned so that the nearest inlay, or the nearest suit, points up
        static Vector2 Sixth(Vector2 p, float from)
        {
            const float each = MathF.Tau / 6;
            var angle = MathF.Atan2(p.X, -p.Y) - from;
            angle -= MathF.Round(angle / each) * each;
            var (sin, cos) = MathF.SinCos(angle);
            return new Vector2(sin, -cos) * p.Length();
        }
        static int Which(Vector2 p) => (int)MathF.Round((MathF.Atan2(p.X, -p.Y) + MathF.Tau - MathF.Tau / 12) / (MathF.Tau / 6)) % 6;
        foreach (var (inside, wide) in (ReadOnlySpan<(float, float)>)[(0.80f, 2.6f), (0.665f, 1.6f)])
            Paint(pixels, x, y, all, p => MathF.Abs(p.Length() - radius * inside) - wide, line);
        Paint(pixels, x, y, all, p => p.Length() - radius * 0.65f, deep);
        const int pearls = 48;
        Paint(pixels, x, y, all, p =>
        {
            var near = MathF.Round(MathF.Atan2(p.Y, p.X) / MathF.Tau * pearls) * MathF.Tau / pearls;
            return (p - radius * 0.733f * new Vector2(MathF.Cos(near), MathF.Sin(near))).Length() - 4.2f;
        }, line);
        // Fine rays behind the value
        Paint(pixels, x, y, all, p => p.Length() > radius * 0.635f || p.Length() < radius * 0.52f ? 1 : MathF.Abs(MathF.Sin(MathF.Atan2(p.Y, p.X) * 36)) * p.Length() / 36 - 0.7f, line);
        Paint(pixels, x, y, all, p => Suit(Sixth(p, MathF.Tau / 12) + new Vector2(0, radius * 0.895f), Which(p) % 4, 27), letters);
        Text(pixels, text, x, y, (int)(radius * 1.2f), 136, gold ? new Vector3(40, 22, 4) : letters, false);
    }

    // The face of a plaque: rays from a dark oval with the value, in a double gold line with round corners
    private static void Plaque(Picture pixels, int value, string text)
    {
        var (left, top) = PrintPlan.PlaquePixels(value);
        var half = new Vector2(PrintPlan.PlaqueWide, PrintPlan.PlaqueHigh) / 2;
        var (x, y, all, oval) = (left + (int)half.X, top + (int)half.Y, half - new Vector2(8), new Vector2(212, 126));
        var deep = (value - Pile.FirstPlaque) switch { 0 => new Vector3(3, 38, 25), 1 => new Vector3(48, 4, 16), _ => new Vector3(16, 15, 20) };
        var (outer, inner, stone) = (half - new Vector2(13), half - new Vector2(25), half - new Vector2(58));
        // The corners bend inwards, around the stones
        float Inside(Vector2 p, Vector2 size, float around) => MathF.Max(Box(p, size, 6), around - (Vector2.Abs(p) - stone).Length());
        Paint(pixels, x, y, all, p => Inside(p, inner, 52) > -4 || Oval(p, oval) < 22 ? 1 : MathF.Abs(MathF.Sin(MathF.Atan2(p.Y, p.X) * 24)) * p.Length() / 24 - 0.6f, Gold);
        Paint(pixels, x, y, all, p => MathF.Abs(Box(p, outer, 8)) - 2.4f, Gold);
        Paint(pixels, x, y, all, p => MathF.Abs(Inside(p, inner, 52)) - 1.4f, Gold);
        Paint(pixels, x, y, all, p => MathF.Abs((Vector2.Abs(p) - stone).Length() - 36) - 3.2f, Gold);
        Paint(pixels, x, y, all, p => Diamond(Vector2.Abs(p) - stone, new Vector2(22)), Gold);
        Paint(pixels, x, y, all, p => Oval(p, oval), deep);
        foreach (var (inside, wide) in (ReadOnlySpan<(float, float)>)[(0, 4.5f), (12, 1.3f)])
            Paint(pixels, x, y, all, p => MathF.Abs(Oval(p, oval) + inside) - wide, Gold);
        Paint(pixels, x, y, all, p => MathF.Abs(Oval(p, oval) - 14) - 1.4f, Gold);
        Text(pixels, text, x, y - 4, (int)(oval.X * 1.66f), 172, Gold, false);
    }

    // Diamond, heart, club, spade, upright, about this high
    private static float Suit(Vector2 p, int suit, float size)
    {
        var (side, y) = (MathF.Abs(p.X) / size, -p.Y / size); // y: upwards
        float Round(float x, float up, float radius) => new Vector2(side - x, y - up).Length() - radius;
        float Slope(float up) => (side * 1.05f + up - 0.44f) * 0.69f;
        var stem = MathF.Max(side - 0.04f - 0.24f * Math.Clamp(-y - 0.2f, 0, 1), MathF.Max(y, -y - 0.48f));
        return size * suit switch
        {
            0 => (side * 1.3f + MathF.Abs(y) - 0.5f) * 0.6f,
            1 => MathF.Min(Round(0.19f, 0.14f, 0.214f), MathF.Max(Slope(-y), y - 0.12f)),
            2 => MathF.Min(MathF.Min(Round(0, 0.26f, 0.18f), Round(0.23f, -0.06f, 0.18f)), stem),
            _ => MathF.Min(MathF.Min(Round(0.18f, -0.1f, 0.2f), MathF.Max(Slope(y), -0.08f - y)), stem),
        };
    }

    // Shapes as the distance in pixels from their edge, less than 0 inside. p is measured from their middle.
    private static float Box(Vector2 p, Vector2 half, float round)
    {
        var apart = Vector2.Abs(p) - half + new Vector2(round);
        return Vector2.Max(apart, Vector2.Zero).Length() + MathF.Min(MathF.Max(apart.X, apart.Y), 0) - round;
    }

    private static float Diamond(Vector2 p, Vector2 half) => (MathF.Abs(p.X) * half.Y + MathF.Abs(p.Y) * half.X - half.X * half.Y) / half.Length();

    private static float Oval(Vector2 p, Vector2 half)
    {
        var (near, steep) = ((p / half).Length(), (p / (half * half)).Length());
        return steep < 1e-6f ? -half.Y : near * (near - 1) / steep;
    }

    private static void Paint(Picture pixels, int x, int y, Vector2 half, Func<Vector2, float> distance, Vector3 color)
    {
        var (wide, high) = ((int)half.X + 8, (int)half.Y + 8);
        for (var row = -high; row <= high; row++)
            for (var column = -wide; column <= wide; column++)
                if (Math.Clamp(0.5f - distance(new Vector2(column, row)), 0, 1) is > 0 and var covered)
                    Blend(pixels, x + column, y + row, color, covered);
    }

    private static void Blend(Picture pixels, int x, int y, Vector3 color, float opacity)
    {
        var i = (y * pixels.Width + x) * 4;
        var under = 1 - opacity;
        var ink = pixels.Rgba;
        ink[i] = (byte)(color.X * opacity + ink[i] * under);
        ink[i + 1] = (byte)(color.Y * opacity + ink[i + 1] * under);
        ink[i + 2] = (byte)(color.Z * opacity + ink[i + 2] * under);
        ink[i + 3] = (byte)(255 * opacity + ink[i + 3] * under);
    }

    // One line around the given middle, made smaller if it is too long. turned: reads from the players' side to the dealer's.
    private static unsafe void Text(Picture pixels, string text, int x, int y, int maxWidth, int letters, Vector3 color, bool turned)
    {
        var context = CreateCompatibleDC(HDC.NULL);
        HFONT font = default;
        HBITMAP bitmap = default;
        try
        {
            SIZE size;
            fixed (char* p = text, face = "Palatino Linotype")
            {
                while (true)
                {
                    font = CreateFontW(-letters, 0, 0, 0, FW.FW_BOLD, 0, 0, 0, DefaultCharset, 0, 0, ANTIALIASED_QUALITY, 0, face);
                    SelectObject(context, font);
                    if (!GetTextExtentPoint32W(context, p, text.Length, &size))
                        return;
                    if (size.cx <= maxWidth || letters <= 8)
                        break;
                    letters = Math.Max(8, Math.Min(letters - 1, letters * maxWidth / size.cx));
                    SelectObject(context, GetStockObject(SystemFont));
                    DeleteObject(font);
                }
                var info = new BITMAPINFO();
                info.bmiHeader.biSize = (uint)sizeof(BITMAPINFOHEADER);
                info.bmiHeader.biWidth = size.cx;
                info.bmiHeader.biHeight = -size.cy; // top row first
                info.bmiHeader.biPlanes = 1;
                info.bmiHeader.biBitCount = 32;
                byte* ink;
                bitmap = CreateDIBSection(context, &info, 0, (void**)&ink, HANDLE.NULL, 0);
                if (bitmap == HBITMAP.NULL)
                    return;
                SelectObject(context, bitmap);
                SetTextColor(context, 0x00FFFFFF);
                SetBkMode(context, TRANSPARENT);
                TextOutW(context, 0, 0, p, text.Length);
                GdiFlush();
                for (var row = 0; row < size.cy; row++)
                    for (var column = 0; column < size.cx; column++)
                        if (ink[(row * size.cx + column) * 4] is > 0 and var strength)
                        {
                            var (across, down) = (column - size.cx / 2, row - size.cy / 2);
                            Blend(pixels, turned ? x + down : x + across, turned ? y - across : y + down, color, strength / 255f);
                        }
            }
        }
        finally
        {
            DeleteDC(context); // first, because it still uses the other two
            DeleteObject(font);
            DeleteObject(bitmap);
        }
    }
}
