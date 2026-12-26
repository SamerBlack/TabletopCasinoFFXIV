using System;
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
    private const int Line = 5;

    private static readonly Vector3 Ivory = new(244, 236, 214), Gold = new(226, 180, 92), Red = new(158, 20, 26), Black = new(18, 18, 21);

    public static byte[] Make()
    {
        var pixels = new byte[PrintPlan.Width * PrintPlan.Height * 4];
        foreach (var field in RouletteLayout.Fields)
        {
            var (left, top, right, bottom) = PrintPlan.Pixels(field.Area);
            // Neighbours share a line
            Fill(pixels, left - Line / 2, top - Line / 2, right + Line / 2 + 1, bottom + Line / 2 + 1, Gold, true);
            if (field.Color != FieldColor.Cloth)
                Fill(pixels, left + Line / 2 + 1, top + Line / 2 + 1, right - Line / 2, bottom - Line / 2, field.Color == FieldColor.Red ? Red : Black, false);
            var letters = char.IsDigit(field.Text[^1]) && field.Text.Length <= 2 ? 100 : 72;
            Text(pixels, field.Text, (left + right) / 2, (top + bottom) / 2, right - left - 24, letters, field.Color == FieldColor.Cloth && field.Text != "0" ? Gold : Ivory);
        }
        for (var number = 0; number < 37; number++)
        {
            var (left, top) = PrintPlan.NumberPixels(number);
            Text(pixels, $"{number}", left + PrintPlan.NumberWide / 2, top + PrintPlan.NumberHigh / 2, PrintPlan.NumberWide - 10, 60, Ivory);
        }
        return pixels;
    }

    private static void Fill(byte[] pixels, int left, int top, int right, int bottom, Vector3 color, bool onlyEdge)
    {
        for (var y = top; y < bottom; y++)
            for (var x = left; x < right; x++)
                if (!onlyEdge || x < left + Line || x >= right - Line || y < top + Line || y >= bottom - Line)
                    Blend(pixels, x, y, color, 1);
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

    // One line around the given middle, made smaller if it is too long
    private static unsafe void Text(byte[] pixels, string text, int x, int y, int maxWidth, int letters, Vector3 color)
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
                            Blend(pixels, x - size.cx / 2 + column, y - size.cy / 2 + row, color, strength / 255f);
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
