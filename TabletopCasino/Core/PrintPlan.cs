using System.Numerics;

namespace TabletopCasino.Core;

// Where things are in the picture that is printed on the cloth and the wheel. In pixels, or as parts of the picture (left, top, right, bottom).
public static class PrintPlan
{
    public const int Width = 2048, Height = 2048, Margin = 24;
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

    // The face of a chip: a square around it, below the numbers
    public const int ChipSize = 328;
    public static (int Left, int Top) ChipPixels(int value) => (Margin + value * (ChipSize + Apart), 1300);

    public static Vector4 Chip(int value)
    {
        var (left, top) = ChipPixels(value);
        return Parts((left, top, left + ChipSize, top + ChipSize));
    }

    // The face of a plaque, below those of the chips. value: which of Pile.Values
    public const int PlaqueWide = 620, PlaqueHigh = 388;
    public static (int Left, int Top) PlaquePixels(int value) => (Margin + (value - Pile.FirstPlaque) * (PlaqueWide + Apart), 1636);

    public static Vector4 Plaque(int value)
    {
        var (left, top) = PlaquePixels(value);
        return Parts((left, top, left + PlaqueWide, top + PlaqueHigh));
    }

    private static Vector4 Parts((int Left, int Top, int Right, int Bottom) p) => new Vector4(p.Left, p.Top, p.Right, p.Bottom) / new Vector4(Width, Height, Width, Height);
}
