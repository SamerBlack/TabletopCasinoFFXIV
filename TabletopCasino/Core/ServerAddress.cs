namespace TabletopCasino.Core;

public static class ServerAddress
{
    private const string ThisPc = "http://127.0.0.1:8798"; // "npm run local" in the server folder

    // shortcut: only the practice server on this PC, change this when there is one online
    public static string Current => ThisPc;

    // Practice guests are only for a server that nobody else uses
    public static bool IsThisPc => Current == ThisPc;
}
