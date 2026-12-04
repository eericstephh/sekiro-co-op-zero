namespace SekiroCoopHub.Core.Models;

public sealed class LauncherSettings
{
    public const int CurrentSchemaVersion = 1;
    public const int DefaultUdpPort = 28100;
    public const int DefaultMaxPlayers = 4;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public string PlayerName { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public TransportMode DefaultTransport { get; set; } = TransportMode.Udp;
    public int UdpPort { get; set; } = DefaultUdpPort;
    public string LastHostAddress { get; set; } = string.Empty;
    public int MaxPlayers { get; set; } = DefaultMaxPlayers;
    public string? GameDirectory { get; set; }
    public string? ModRootPath { get; set; }
    public string? Me3Path { get; set; }
    public string? PreferredAdapterId { get; set; }

    // ZeroTier is the supported route for cracked builds: the mod speaks UDP over
    // the virtual ZeroTier network, so no router port forwarding is involved.
    public bool PreferZeroTier { get; set; } = true;

    // Stable launcher identity for the ZeroTier presence channel. It is not a
    // game identity and carries no secret; it only stops a launcher from listing
    // its own broadcast as another player.
    public string PeerId { get; set; } = string.Empty;

    // What the last prepared session was for ("Host"/"Joiner"), so the presence
    // announcement can tell other launchers that a host is ready before the mod
    // writes its own host line to the log.
    public string LastRole { get; set; } = string.Empty;
    public string? ActiveProfileId { get; set; }
    public List<ModProfile> Profiles { get; set; } = new();
    public List<string> RecentHosts { get; set; } = new();
    public Dictionary<string, string> GameplayOverrides { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public DateTimeOffset UpdatedUtc { get; set; } = DateTimeOffset.UtcNow;

    public LauncherSettings Clone() => new()
    {
        SchemaVersion = SchemaVersion,
        PlayerName = PlayerName,
        Password = Password,
        DefaultTransport = DefaultTransport,
        UdpPort = UdpPort,
        LastHostAddress = LastHostAddress,
        MaxPlayers = MaxPlayers,
        GameDirectory = GameDirectory,
        ModRootPath = ModRootPath,
        Me3Path = Me3Path,
        PreferredAdapterId = PreferredAdapterId,
        PreferZeroTier = PreferZeroTier,
        PeerId = PeerId,
        LastRole = LastRole,
        ActiveProfileId = ActiveProfileId,
        Profiles = Profiles.Select(p => p.Clone()).ToList(),
        RecentHosts = RecentHosts.ToList(),
        GameplayOverrides = new Dictionary<string, string>(GameplayOverrides, StringComparer.OrdinalIgnoreCase),
        UpdatedUtc = UpdatedUtc
    };

    public ModProfile? ActiveProfile => Profiles.FirstOrDefault(p =>
        string.Equals(p.Id.ToString("D"), ActiveProfileId, StringComparison.OrdinalIgnoreCase));

    public void AddRecentHost(string host)
    {
        var value = (host ?? string.Empty).Trim();
        if (value.Length == 0)
        {
            return;
        }

        RecentHosts.RemoveAll(h => string.Equals(h, value, StringComparison.OrdinalIgnoreCase));
        RecentHosts.Insert(0, value);
        if (RecentHosts.Count > 8)
        {
            RecentHosts.RemoveRange(8, RecentHosts.Count - 8);
        }
    }
}

public static class AppConstants
{
    public const string ModDisplayName = "Sekiro Co-op";
    public const string OfficialModVersion = OfficialModRelease.Version;
    public const string SourceSchemaVersion = OfficialModRelease.PublicSourceVersion;
    public const string ModRepositoryUrl = "https://github.com/Tihvert/sekiro-coop";
    public const string ModReadmeUrl = "https://github.com/Tihvert/sekiro-coop#readme";
    public const string ModReleasesUrl = "https://github.com/Tihvert/sekiro-coop/releases";
    public const string Me3ReleasesUrl = "https://github.com/garyttierney/me3/releases";
    public const string Me3DocumentationUrl = "https://me3.readthedocs.io/en/latest/";
    public const string SekiroSteamAppId = "814380";
    public const string SekiroSteamStoreUrl = "https://store.steampowered.com/app/814380/";
    public const string ZeroTierDownloadUrl = "https://www.zerotier.com/download/";
    public const string GitHubProfileUrl = "https://github.com/eericstephh";
    public const string GitHubHandle = "@eericstephh";
    public const string SupportedGameVersion = "1.06";

    // Sekiro Co-op 1.0.11-beta accepts only this exact sekiro.exe size. The
    // launcher shows it so a repack mismatch is visible before launching.
    public const long SupportedSekiroExeSize = 68_005_144;
    public const string ModDllName = "sekiro_coop.dll";
    public const string ModSettingsFileName = "sekiro_coop_settings.ini";
    public const string ModJoinCodeFileName = "udp_join_code.txt";
    public const string ModProfileFileName = "launcher-sekiro-coop.me3";
    public const string ModInstallManifestFileName = "sekirohub-install.json";
    public const int MinimumPlayers = 2;
    public const int MaximumPlayers = 6;

    // The launcher only renders four party slots. A larger party never appears here;
    // the mod's own overlay is the only place a fifth or sixth player is visible.
    public const int LauncherVisibleSlots = 4;
}

public sealed class AppPaths
{
    public AppPaths(string roamingRoot, string localRoot)
    {
        RoamingRoot = roamingRoot;
        LocalRoot = localRoot;
    }

    public string RoamingRoot { get; }
    public string LocalRoot { get; }
    public string SettingsFile => Path.Combine(RoamingRoot, "settings.dat");
    public string LogDirectory => Path.Combine(LocalRoot, "logs");
    public string BackupDirectory => Path.Combine(LocalRoot, "backups");
    public string ModsDirectory => Path.Combine(LocalRoot, "mods");
    public string CrashDirectory => Path.Combine(LocalRoot, "crash-reports");
    public string SekiroTogetherLocalDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "sekiro-coop");
    public string ModLogFile => Path.Combine(SekiroTogetherLocalDirectory, "log.txt");
    public string ModSaveBackupDirectory => Path.Combine(SekiroTogetherLocalDirectory, "save-backups");

    public static AppPaths CreateDefault()
    {
        // Overrides keep runtime verification and automated UI checks away from the real user profile.
        var roaming = Environment.GetEnvironmentVariable("SEKIROCOOPHUB_ROAMING_ROOT");
        if (string.IsNullOrWhiteSpace(roaming))
        {
            roaming = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "SekiroCoopHub");
        }

        var local = Environment.GetEnvironmentVariable("SEKIROCOOPHUB_LOCAL_ROOT");
        if (string.IsNullOrWhiteSpace(local))
        {
            local = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SekiroCoopHub");
        }

        return new AppPaths(roaming, local);
    }
}
