using System.Numerics;

namespace TabletopCasino.Core;

// Where things are in the picture that is printed on the cloth and the wheel. In pixels, or as parts of the picture (left, top, right, bottom).
public static class PrintPlan
{
    public const int Width = 2048, Height = 1280, Margin = 24;
    public const int PerYalm = 1420;
    public const int NumberWide = 72, NumberHigh = 84;

    private const int NumbersTop = 1040, InRow = 25, Apart = 8;

    public static (int Left, int Top, int Right, int Bottom) Pixels(Area area)
    {
        var from = RouletteLayout.Printed;
        int Place(float at, float start) => Margin + (int)((at - start) * PerYalm + 0.5f);
        return (Place(area.Left, from.Left), Place(area.Top, from.Top), Place(area.Right, from.Left), Place(area.Bottom, from.Top));
    }

    public static (int Left, int Top) NumberPixels(int number) =>
        (Margin + number % InRow * (NumberWide + Apart), NumbersTop + number / InRow * (NumberHigh + Apart));

    public static readonly Vector4 Cloth = Parts(Pixels(RouletteLayout.Printed));

    public static readonly (int Left, int Top, int Right, int Bottom) BannerPixels =
        (Margin, 926, Margin + (int)((RouletteLayout.Banner.Right - RouletteLayout.Banner.Left) * PerYalm), 926 + (int)((RouletteLayout.Banner.Bottom - RouletteLayout.Banner.Top) * PerYalm));
    public static readonly Vector4 Banner = Parts(BannerPixels);

    public static Vector4 Number(int number)
    {
        var (left, top) = NumberPixels(number);
        return Parts((left, top, left + NumberWide, top + NumberHigh));
    }

    // The value on a chip, right of the last number: a square around the round middle of the chip
    public const int ChipSize = 140;
    public static (int Left, int Top) ChipPixels(int value) => (NumberPixels(36).Left + NumberWide + Apart + value * (ChipSize + Apart), NumberPixels(36).Top);

    public static Vector4 Chip(int value)
    {
        var (left, top) = ChipPixels(value);
        return Parts((left, top, left + ChipSize, top + ChipSize));
    }

    private static Vector4 Parts((int Left, int Top, int Right, int Bottom) p) => new Vector4(p.Left, p.Top, p.Right, p.Bottom) / new Vector4(Width, Height, Width, Height);
}
