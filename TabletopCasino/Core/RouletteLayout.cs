using System;
using System.Collections.Generic;
using System.Linq;

namespace TabletopCasino.Core;

// A rectangle on the cloth, in yalms. Top is the dealer's side.
public readonly record struct Area(float Left, float Top, float Right, float Bottom);

public enum FieldColor { Cloth, Red, Black }

public readonly record struct Field(string Text, Area Area, FieldColor Color);

// Sizes in yalms. The middle of the table stands at 0, 0, 0. The dealer is at -Z, the players at +Z with the wheel at their left (-X).
public static class RouletteLayout
{
    public const float HalfLength = 1.3f, HalfWidth = 0.55f, Rim = 0.07f, TopY = 0.535f;
    public const float WheelX = -0.80f;

    private const float Cell = 0.1f, Row = 0.14f, Outside = 0.1f, Left = -0.12f, Top = -0.31f;
    private const float Bottom = Top + 3 * Row + 2 * Outside;

    // The part of the cloth that is printed
    public static readonly Area Printed = new(Left - Cell, Top, Left + 13 * Cell, Bottom);

    // Words below the fields, only on the high rollers' cloth
    public static readonly Area Banner = new(-0.10f, 0.360f, 1.06f, 0.430f);

    private static readonly HashSet<int> Red = [1, 3, 5, 7, 9, 12, 14, 16, 18, 19, 21, 23, 25, 27, 30, 32, 34, 36];

    public static bool IsRed(int number) => Red.Contains(number);

    public static Area Number(int number)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(number);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(number, 36);
        if (number == 0)
            return new Area(Left - Cell, Top, Left, Top + 3 * Row);
        var (column, row) = ((number - 1) / 3, 2 - (number - 1) % 3);
        return new Area(Left + column * Cell, Top + row * Row, Left + (column + 1) * Cell, Top + (row + 1) * Row);
    }

    public static readonly IReadOnlyList<Field> Fields = MakeFields();

    private static List<Field> MakeFields()
    {
        var fields = Enumerable.Range(0, 37)
            .Select(n => new Field($"{n}", Number(n), n == 0 ? FieldColor.Cloth : IsRed(n) ? FieldColor.Red : FieldColor.Black)).ToList();
        for (var row = 0; row < 3; row++)
            fields.Add(new Field("2 to 1", new Area(Left + 12 * Cell, Top + row * Row, Left + 13 * Cell, Top + (row + 1) * Row), FieldColor.Cloth));
        const float dozens = Top + 3 * Row, halves = dozens + Outside;
        foreach (var (i, text) in new[] { "1st 12", "2nd 12", "3rd 12" }.Index())
            fields.Add(new Field(text, new Area(Left + i * 4 * Cell, dozens, Left + (i + 1) * 4 * Cell, halves), FieldColor.Cloth));
        foreach (var (i, text) in new[] { "1 to 18", "EVEN", "RED", "BLACK", "ODD", "19 to 36" }.Index())
            fields.Add(new Field(text, new Area(Left + i * 2 * Cell, halves, Left + (i + 1) * 2 * Cell, Bottom),
                text == "RED" ? FieldColor.Red : text == "BLACK" ? FieldColor.Black : FieldColor.Cloth));
        return fields;
    }
}
