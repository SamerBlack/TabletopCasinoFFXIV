using System;
using System.Linq;
using System.Numerics;
using TabletopCasino.Core;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace TabletopCasino.World;

// The picture that is printed on the cloth and the wheel, see PrintPlan.
// 4 bytes per pixel: red, green, blue, opacity, with the colours already multiplied by the opacity.
public static class TablePicture
{
    private const int DefaultCharset = 1, SystemFont = 13; // from wingdi.h
    private const float Line = 5;

    private static readonly Vector3 Ivory = new(246, 240, 222), Gold = new(232, 196, 120), Red = new(170, 18, 26), Black = new(16, 16, 19);

    public static byte[] Make(bool highRoller)
    {
        var pixels = new byte[PrintPlan.Width * PrintPlan.Height * 4];
        var letters = highRoller ? Gold : Ivory;
        foreach (var field in RouletteLayout.Fields)
        {
            var (left, top, right, bottom) = PrintPlan.Pixels(field.Area);
            var (x, y) = ((left + right) / 2, (top + bottom) / 2);
            var half = new Vector2(right - left, bottom - top) / 2;
            var zero = field.Text == "0";
            // The line around it, shared with its neighbours. Zero is round on the side of the wheel.
            Paint(pixels, x, y, half, p => MathF.Abs(Box(p, half, zero && p.X < 0 ? 68 : 0)) - Line / 2, Gold);
            var color = field.Color == FieldColor.Red ? Red : Black;
            if (field.Text is "RED" or "BLACK")
            {
                var size = half - new Vector2(20, 14);
                Paint(pixels, x, y, half, p => Diamond(p, size) - (highRoller ? 6 : 4), letters);
                Paint(pixels, x, y, half, p => Diamond(p, size), color);
            }
            else if (field.Color != FieldColor.Cloth)
            {
                var size = half - new Vector2(13, 17);
                if (highRoller)
                    Paint(pixels, x, y, half, p => Oval(p, size) - 5, Gold);
                Paint(pixels, x, y, half, p => Oval(p, size), color);
                Text(pixels, field.Text, x, y, (int)(size.X * 1.5f), 96, Ivory, false);
            }
            else if (field.Text == "2 to 1")
                Text(pixels, field.Text, x, y, bottom - top - 30, 74, letters, true);
            else
                Text(pixels, field.Text, x, y, right - left - 30, zero ? 110 : 80, letters, false);
        }
        if (highRoller)
            Banner(pixels);
        for (var number = 0; number < 37; number++)
        {
            var (left, top) = PrintPlan.NumberPixels(number);
            Text(pixels, $"{number}", left + PrintPlan.NumberWide / 2, top + PrintPlan.NumberHigh / 2, PrintPlan.NumberWide - 10, 62, Ivory, false);
        }
        foreach (var (i, value) in Pile.Values.Index())
        {
            var (left, top) = PrintPlan.ChipPixels(i);
            Text(pixels, Pile.Short(value), left + PrintPlan.ChipSize / 2, top + PrintPlan.ChipSize / 2, PrintPlan.ChipSize - 14, 92, i == TableShapes.GoldChip ? Black : Ivory, false);
        }
        return pixels;
    }

    // HIGH ROLLER between two lines that end in diamonds
    private static void Banner(byte[] pixels)
    {
        var (left, top, right, bottom) = PrintPlan.BannerPixels;
        var (x, y) = ((left + right) / 2, (top + bottom) / 2);
        Text(pixels, "H I G H   R O L L E R", x, y, 780, 84, Gold, false);
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            var line = new Vector2(150, 2);
            foreach (var (away, up) in (ReadOnlySpan<(int, int)>)[(590, -7), (590, 7)])
                Paint(pixels, x + side * away, y + up, line, p => Box(p, line, 0), Gold);
            foreach (var (away, size) in (ReadOnlySpan<(int, int)>)[(432, 11), (590, 17), (752, 11)])
                Paint(pixels, x + side * away, y, new Vector2(size), p => Diamond(p, new Vector2(size)), Gold);
        }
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

    private static void Paint(byte[] pixels, int x, int y, Vector2 half, Func<Vector2, float> distance, Vector3 color)
    {
        var (wide, high) = ((int)half.X + 8, (int)half.Y + 8);
        for (var row = -high; row <= high; row++)
            for (var column = -wide; column <= wide; column++)
                if (Math.Clamp(0.5f - distance(new Vector2(column, row)), 0, 1) is > 0 and var covered)
                    Blend(pixels, x + column, y + row, color, covered);
    }

    private static void Blend(byte[] pixels, int x, int y, Vector3 color, float opacity)
    {
        var i = (y * PrintPlan.Width + x) * 4;
        var under = 1 - opacity;
        pixels[i] = (byte)(color.X * opacity + pixels[i] * under);
        pixels[i + 1] = (byte)(color.Y * opacity + pixels[i + 1] * under);
        pixels[i + 2] = (byte)(color.Z * opacity + pixels[i + 2] * under);
        pixels[i + 3] = (byte)(255 * opacity + pixels[i + 3] * under);
    }

    // One line around the given middle, made smaller if it is too long. turned: reads from the players' side to the dealer's.
    private static unsafe void Text(byte[] pixels, string text, int x, int y, int maxWidth, int letters, Vector3 color, bool turned)
    {
        var context = CreateCompatibleDC(HDC.NULL);
        HFONT font = default;
        HBITMAP bitmap = default;
        try
        {
            SIZE size;
            fixed (char* p = text, face = "Times New Roman")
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
