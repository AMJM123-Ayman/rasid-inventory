using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Rasid.Web.Infrastructure;
using Xunit;

namespace Rasid.IntegrationTests.Screens;

public sealed partial class LocalizationTests
{
    [Fact]
    public void Arabic_uses_western_digits_and_the_gregorian_calendar()
    {
        var arabic = Localization.CreateArabic();

        Assert.Equal("1,234.5", 1234.5m.ToString("#,0.##", arabic));
        Assert.Equal("2026", new DateTime(2026, 12, 16, 0, 0, 0, DateTimeKind.Utc).ToString("yyyy", arabic));
        Assert.IsType<GregorianCalendar>(arabic.DateTimeFormat.Calendar);
    }

    [Fact]
    public void Every_text_used_by_the_screens_exists_in_arabic_and_english()
    {
        var web = Path.Combine(RepositoryRoot(), "src", "Rasid.Web");
        var arabic = Keys(Path.Combine(web, "Resources", "SharedResource.ar.resx"));
        var english = Keys(Path.Combine(web, "Resources", "SharedResource.en.resx"));

        var used = Directory.EnumerateFiles(web, "*.cs*", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .SelectMany(f => UsedKey().Matches(File.ReadAllText(f)).Select(m => m.Groups["key"].Value))
            .ToHashSet();

        Assert.Equal(arabic.Order(), english.Order());
        Assert.Empty(used.Except(arabic));
        Assert.True(used.Count > 30, $"Only {used.Count} keys found; the pattern probably stopped matching.");
    }

    private static HashSet<string> Keys(string resx) =>
        XDocument.Load(resx).Root!.Elements("data").Select(d => (string)d.Attribute("name")!).ToHashSet();

    private static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Rasid.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Rasid.slnx not found above the test output.");
    }

    // T["Key"], text["Key"], Name = "Key", ErrorMessage = "Key". Keys the error page builds from the status code are not seen here.
    [GeneratedRegex("(?:\\b(?:T|text)\\[\"|(?:Name|ErrorMessage) = \")(?<key>[A-Za-z]+)\"")]
    private static partial Regex UsedKey();
}
