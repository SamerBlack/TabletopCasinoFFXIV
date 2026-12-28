namespace TabletopCasino.Core;

public static class ServerAddress
{
    public const string Online = "https://tabletop-casino.tabletop-chess-server.workers.dev";
    private const string ThisPc = "http://127.0.0.1:8798"; // "npm run local" in the server folder

    // Only the copy under Dev Tools can use the practice server
    public static bool CanPractice { get; set; }

    // Practice guests are only for a server that nobody else uses
    public static bool IsThisPc { get; set; }

    public static string Current => IsThisPc ? ThisPc : Online;
}
