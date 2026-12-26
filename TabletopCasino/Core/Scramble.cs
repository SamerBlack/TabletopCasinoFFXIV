using System;
using System.Security.Cryptography;
using System.Text;

namespace TabletopCasino.Core;

// Turns a character or a place into the scrambled id the server knows it by. Changing this cuts people off from older versions.
public static class Scramble
{
    public static string Player(string name, string homeWorld) => Id("player", $"{name}@{homeWorld}");

    // area tells copies of the same zone apart: its instance, housing ward or house
    public static string Place(uint world, uint zone, string area) => Id("place", $"{world}|{zone}|{area}");

    // Several groups can be in the same duty at once without seeing each other, and one party can come from several worlds.
    // So a party is a place of its own, and so is a player without one.
    public static string Duty(uint zone, long party, string player) => Id("duty", party == 0 ? $"{zone}|alone {player}" : $"{zone}|party {party}");

    private static string Id(string kind, string text) =>
        Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes($"tabletop-casino|{kind}|{text}")).AsSpan(0, 16))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
