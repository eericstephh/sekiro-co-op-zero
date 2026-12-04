using SekiroCoopHub.ModIntegration.Ini;

namespace SekiroCoopHub.Tests;

public sealed class IniDocumentTests
{
    [Fact]
    public void SetUpdatesKeyValueInPlaceAndKeepsComments()
    {
        var document = IniDocument.Parse(
            "; generated comment\n" +
            "[NETWORK]\n" +
            "password = old   ; keep this note\n" +
            "udp_port = 28100\n" +
            "\n" +
            "[GAMEPLAY]\n" +
            "share_loot = 1\n");

        document.Set("password", "new-secret");

        var text = document.ToText();
        Assert.Contains("; generated comment", text, StringComparison.Ordinal);
        Assert.Contains("; keep this note", text, StringComparison.Ordinal);
        Assert.Contains("password", text, StringComparison.Ordinal);
        Assert.Contains("new-secret", text, StringComparison.Ordinal);
        Assert.DoesNotContain("old", text, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("new-secret", document.Get("PASSWORD"));
        Assert.Equal("28100", document.Get("udp_port"));
        Assert.Contains("password = new-secret ; keep this note", text, StringComparison.Ordinal);
    }

    [Fact]
    public void UpdatesEveryDuplicateKeyBecauseModLooksUpGlobally()
    {
        var document = IniDocument.Parse("password = first\n[OTHER]\npassword = second\n");
        document.Set("password", "shared");
        Assert.Equal(2, CountLinesContaining(document.ToText(), "password = shared"));
    }

    [Fact]
    public void InsertsNewKeyIntoMatchingSection()
    {
        var document = IniDocument.Parse("[GAMEPLAY]\nshare_loot = 1\n\n[ADVANCED]\nnative_session = 1\n");
        document.Set("max_players", "4", "ADVANCED");

        var text = document.ToText();
        var advanced = text.IndexOf("[ADVANCED]", StringComparison.Ordinal);
        var inserted = text.IndexOf("max_players = 4", StringComparison.Ordinal);
        Assert.True(advanced >= 0);
        Assert.True(inserted > advanced);
        Assert.Equal("4", document.Get("max_players"));
    }

    [Fact]
    public void CreatesSectionWhenMissing()
    {
        var document = IniDocument.Parse("password = abc\n");
        document.Set("boss_spectate", "1", "GAMEPLAY");
        Assert.Contains("[GAMEPLAY]", document.ToText(), StringComparison.Ordinal);
        Assert.Equal("1", document.Get("boss_spectate"));
    }

    [Fact]
    public void RejectsKeysAndValuesThatWouldCorruptTheIni()
    {
        var document = IniDocument.Parse(string.Empty);
        Assert.Throws<ArgumentException>(() => document.Set("bad=key", "x"));
        Assert.Throws<ArgumentException>(() => document.Set("key", "line1\nline2"));
        Assert.Throws<ArgumentException>(() => document.Set(string.Empty, "x"));
    }

    [Fact]
    public void PreservesLineEndingsAndReportsBomEncoding()
    {
        var document = IniDocument.Parse("\uFEFF[NETWORK]\r\npassword = abc\r\n");
        document.Set("password", "xyz");
        var text = document.ToText();
        Assert.StartsWith("[NETWORK]\r\n", text, StringComparison.Ordinal);
        Assert.Contains("\r\npassword = xyz\r\n", text, StringComparison.Ordinal);
        Assert.Equal("xyz", document.Get("password"));
        Assert.Contains((byte)0xEF, document.GetEncoding().GetPreamble());
    }

    private static int CountLinesContaining(string text, string needle)
    {
        var count = 0;
        foreach (var line in text.Split('\n'))
        {
            if (line.Contains(needle, StringComparison.OrdinalIgnoreCase))
            {
                count++;
            }
        }

        return count;
    }
}
