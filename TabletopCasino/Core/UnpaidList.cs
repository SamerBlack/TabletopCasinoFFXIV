using System;
using System.Collections.Generic;
using System.Linq;

namespace TabletopCasino.Core;

// A total that isn't settled, saved on this PC only. Amount: what the other one owes this player, or this player owes them when it is less than 0.
public sealed class Unpaid
{
    public string Table { get; set; } = "";
    public string Other { get; set; } = ""; // the scrambled id
    public string Name { get; set; } = "";
    public long Amount { get; set; }
    public DateTime When { get; set; }
}

public static class UnpaidList
{
    public const string NoName = "Unknown player";

    // Brings the list in line with a table. Returns whether something changed, so it can be saved.
    public static bool Update(List<Unpaid> list, RouletteGame game, string me, Func<string, string?> nameOf, DateTime now)
    {
        if (!game.Gil)
            return false;
        var changed = false;
        foreach (var (player, hostOwes) in game.Owed)
        {
            var isHost = game.Host == me;
            if (!isHost && player != me)
                continue;
            var (other, amount) = isHost ? (player, -hostOwes) : (game.Host, hostOwes);
            var known = list.FirstOrDefault(u => u.Table == game.Id && u.Other == other);
            if (amount == 0)
            {
                changed |= known != null && list.Remove(known);
                continue;
            }
            var name = nameOf(other) ?? known?.Name ?? NoName;
            if (known == null)
                list.Add(known = new Unpaid { Table = game.Id, Other = other });
            else if (known.Amount == amount && known.Name == name)
                continue;
            (known.Amount, known.Name, known.When, changed) = (amount, name, now, true);
        }
        return changed;
    }
}
