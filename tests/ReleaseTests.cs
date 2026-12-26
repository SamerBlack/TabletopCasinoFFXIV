using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Xml.Linq;

namespace TabletopCasino.Tests;

public class ReleaseTests
{
    private static string Root([CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here)!, "..");

    // Installed copies read the icon from the project file, the list of add-ons reads repo.json
    [Fact]
    public void The_install_list_matches_the_project()
    {
        var project = XDocument.Load(Path.Combine(Root(), "TabletopCasino", "TabletopCasino.csproj"));
        string Of(string name) => project.Descendants(name).Single().Value;
        var entry = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root(), "repo.json"))).RootElement[0];

        Assert.Equal(Of("Version"), entry.GetProperty("AssemblyVersion").GetString());
        Assert.Equal(Of("Version"), entry.GetProperty("TestingAssemblyVersion").GetString());
        Assert.Equal(Of("IconUrl"), entry.GetProperty("IconUrl").GetString());
        foreach (var link in new[] { "DownloadLinkInstall", "DownloadLinkUpdate", "DownloadLinkTesting" })
            Assert.Contains($"/v{Of("Version")}/", entry.GetProperty(link).GetString());
    }
}
