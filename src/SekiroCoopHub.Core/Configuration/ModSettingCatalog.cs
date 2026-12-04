namespace SekiroCoopHub.Core.Configuration;

public enum ModSettingInput
{
    Toggle,
    Number,
    Choice
}

public sealed record ModSettingChoice(string Value, string Label);

public sealed record ModSettingDefinition(
    string Key,
    string Section,
    string Label,
    string Description,
    ModSettingInput Input,
    string DefaultValue,
    double Minimum = 0,
    double Maximum = 0,
    IReadOnlyList<ModSettingChoice>? Choices = null,
    bool RequiresRestart = false,
    bool HostAuthoritative = false,
    bool AllowDecimals = false)
{
    public bool IsBoolean => Input == ModSettingInput.Toggle;

    public string RangeLabel => $"{FormatBound(Minimum)} - {FormatBound(Maximum)}";

    private string FormatBound(double value) =>
        value.ToString(AllowDecimals ? "0.###" : "0", System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>
/// Settings verified against the official Sekiro Co-op 1.0.11-beta embedded template.
/// The public source tree is 1.0.9-beta, so the launcher labels the binary provenance separately.
/// No key is present here unless it appears in that template and the mod's own parser.
/// The [DEBUG] section is never exposed by the launcher.
/// </summary>
public static class ModSettingCatalog
{
    public const string NetworkSection = "ADVANCED";

    public static IReadOnlyList<ModSettingDefinition> All { get; } = new List<ModSettingDefinition>
    {
        new("share_loot", "GAMEPLAY", "Share loot",
            "Each player receives their own drops from enemies killed by a companion.", ModSettingInput.Toggle, "1", HostAuthoritative: true),
        new("share_exp", "GAMEPLAY", "Share experience",
            "Each player receives experience from enemies killed by a companion.", ModSettingInput.Toggle, "1", HostAuthoritative: true),
        new("boss_spectate", "GAMEPLAY", "Boss spectating",
            "After dying in a boss fight, wait or spectate until the boss or the whole party falls.", ModSettingInput.Toggle, "1", HostAuthoritative: true),
        new("spectate_camera", "GAMEPLAY", "Spectator camera",
            "How the camera behaves while waiting after a boss death.", ModSettingInput.Choice, "1",
            Choices: new[]
            {
                new ModSettingChoice("0", "Death screen only"),
                new ModSettingChoice("1", "Follow a living player"),
                new ModSettingChoice("2", "Death screen + camera")
            }, HostAuthoritative: true),
        new("death_refill", "GAMEPLAY", "Refill after death reload",
            "After a death reload, restore HP, gourd, Resurrect and restocked items without respawning enemies.", ModSettingInput.Toggle, "1", HostAuthoritative: true),
        new("death_debuffs", "GAMEPLAY", "Death debuffs",
            "Every death lowers max HP and posture by 10% (up to 5 stacks). Resting at an idol clears it.", ModSettingInput.Toggle, "1", HostAuthoritative: true),
        new("join_rest", "GAMEPLAY", "Rest on join",
            "When joining, rest at the arrival idol so enemies killed earlier are alive again.", ModSettingInput.Toggle, "1", HostAuthoritative: true),
        new("easy_talk_prompt", "GAMEPLAY", "Easy talk prompt",
            "Talk to NPCs from any side and a bit further away (this player only). v1.0.11-beta breaks the talk " +
            "prompt at some camera angles while this is on (upstream issue #4), so keep it off until the mod fixes it.",
            ModSettingInput.Toggle, "0", RequiresRestart: true, HostAuthoritative: false),
        new("boss_reward", "GAMEPLAY", "Share boss rewards",
            "Companions also receive boss item rewards.", ModSettingInput.Toggle, "1", HostAuthoritative: true),
        new("auto_follow", "GAMEPLAY", "Auto-follow idol warps",
            "Follow a companion's idol warps automatically instead of travelling freely.", ModSettingInput.Toggle, "0", HostAuthoritative: true),
        new("enemy_health_scaling", "GAMEPLAY", "Enemy health scaling",
            "Percent added to regular enemy health for each additional player. 0 disables it. The host's value applies to everyone.",
            ModSettingInput.Number, "60", 0, 1000, HostAuthoritative: true),
        new("boss_health_scaling", "GAMEPLAY", "Boss health scaling",
            "Percent added to boss health for each additional player. The host's value applies to everyone.",
            ModSettingInput.Number, "50", 0, 1000, HostAuthoritative: true),
        new("enemy_posture_scaling", "GAMEPLAY", "Enemy posture scaling",
            "Percent added to regular enemy posture for each additional player. The host's value applies to everyone.",
            ModSettingInput.Number, "60", 0, 1000, HostAuthoritative: true),
        new("boss_posture_scaling", "GAMEPLAY", "Boss posture scaling",
            "Percent added to boss posture for each additional player. The host's value applies to everyone.",
            ModSettingInput.Number, "50", 0, 1000, HostAuthoritative: true),
        new("sync_posture", "GAMEPLAY", "Sync posture",
            "A companion's hits also fill the host's enemy posture, and their deathblows consume boss lives on the host.",
            ModSettingInput.Toggle, "1", HostAuthoritative: true),
        new("share_key_items", "GAMEPLAY", "Share key items",
            "Give key items granted by NPCs and events to companions; world pickups and shops stay personal.",
            ModSettingInput.Toggle, "1", HostAuthoritative: true),
        new("boss_persist_on_death", "GAMEPLAY", "Boss persists through deaths",
            "Keep a boss's lost health and lives when a player dies and reloads; only a rest or a full party wipe resets it.",
            ModSettingInput.Toggle, "1", HostAuthoritative: true),
        new("allow_cross_cycle", "GAMEPLAY", "Allow different NG cycles",
            "Allow co-op between different New Game cycles. Set the same value on every PC; enemy HP would otherwise differ.",
            ModSettingInput.Toggle, "0", HostAuthoritative: false),
        new("fps_unlock", "DISPLAY", "Unlock to 120 FPS",
            "Unlock the frame rate to 120 FPS.", ModSettingInput.Toggle, "1"),
        new("vsync", "DISPLAY", "VSync enabled",
            "Enable the game's VSync. With 0 the mod turns VSync off (required for 120 FPS on a 60 Hz screen).",
            ModSettingInput.Toggle, "0"),
        new("overhead_player_display", "DISPLAY", "Overhead player display",
            "What appears above a companion's character.", ModSettingInput.Choice, "0",
            Choices: new[]
            {
                new ModSettingChoice("0", "Name and ping"),
                new ModSettingChoice("1", "Name only"),
                new ModSettingChoice("2", "Nothing")
            }),
        new("party_hp_bars", "DISPLAY", "Party HP bars",
            "Master switch for the other players' health bars.", ModSettingInput.Toggle, "1"),
        new("party_hp_scale", "DISPLAY", "Party HP bar size",
            "Party HP bar size in percent (50-200).", ModSettingInput.Number, "100", 50, 200),
        new("show_status_overlay", "DISPLAY", "Co-op status line",
            "Show the co-op status line in the top-left corner.", ModSettingInput.Toggle, "1"),
        new("native_session", "ADVANCED", "Native enemy sync",
            "Use the game's own online code for enemy sync, carried over the mod's connection. Both players must set the same value before starting the game.",
            ModSettingInput.Toggle, "1", RequiresRestart: true, HostAuthoritative: false),
        new("native_session_stage", "ADVANCED", "Native sync stage",
            "Stage 1 counts the game's packets only; 2 adds enemies and hits; 3 adds small player packets; 4 adds doors and levers. Same value on both machines.",
            ModSettingInput.Choice, "3", RequiresRestart: true,
            Choices: new[]
            {
                new ModSettingChoice("1", "1 - packet accounting"),
                new ModSettingChoice("2", "2 - enemies and hits"),
                new ModSettingChoice("3", "3 - + player packets (default)"),
                new ModSettingChoice("4", "4 - + doors and levers (experimental)")
            }, HostAuthoritative: false),
        new("spectate_orbit", "GAMEPLAY", "Spectator camera steering",
            "While spectating: 1 = the game's own camera input orbits the view, 2 = gamepad right stick, 0 = fixed camera behind the watched player.",
            ModSettingInput.Choice, "1",
            Choices: new[]
            {
                new ModSettingChoice("0", "Fixed behind the player"),
                new ModSettingChoice("1", "Game camera input"),
                new ModSettingChoice("2", "Gamepad right stick")
            }, HostAuthoritative: true),
        new("spectate_orbit_speed", "GAMEPLAY", "Spectator orbit speed",
            "Stick orbit speed multiplier (1.0 = 150 degrees per second, range 0.1-5.0).",
            ModSettingInput.Number, "1.0", 0.1, 5.0, AllowDecimals: true, HostAuthoritative: true),
        new("spectate_lock", "GAMEPLAY", "Spectator lock-on",
            "Lock on while spectating (toggle with the configured key or right stick click).",
            ModSettingInput.Toggle, "1", HostAuthoritative: true),
        new("spectate_lock_key", "GAMEPLAY", "Spectator lock-on key",
            "Windows virtual-key code in decimal (4 = middle mouse, 0 = none, range 0-255).",
            ModSettingInput.Number, "4", 0, 255, HostAuthoritative: true),
        new("spectate_switch_key", "GAMEPLAY", "Spectator switch key",
            "Key that moves the spectator camera to the next living player (decimal virtual-key code, 0 = none, range 0-255).",
            ModSettingInput.Number, "5", 0, 255, HostAuthoritative: true),
        new("spectate_mouse", "GAMEPLAY", "Spectator mouse look",
            "While spectating, mouse movement and arrow keys steer the camera when the game's own camera input is frozen.",
            ModSettingInput.Toggle, "1", HostAuthoritative: true),
        new("spectate_mouse_sens", "GAMEPLAY", "Spectator mouse sensitivity",
            "Mouse look sensitivity multiplier for the spectator camera (1.0 = 0.15 degrees per pixel, range 0.1-10.0).",
            ModSettingInput.Number, "1.0", 0.1, 10.0, AllowDecimals: true, HostAuthoritative: true),
        new("spectate_lock_height", "GAMEPLAY", "Spectator lock-on height",
            "Aim point above the target's feet in metres (range 0-5.0).",
            ModSettingInput.Number, "1.5", 0, 5.0, AllowDecimals: true, HostAuthoritative: true),
        new("spectate_recenter_s", "GAMEPLAY", "Spectator recenter delay",
            "Seconds without steering before the camera swings behind the watched player (0 = never, range 0-60).",
            ModSettingInput.Number, "0", 0, 60, AllowDecimals: true, HostAuthoritative: true),
        new("spectate_replay_load", "GAMEPLAY", "Spectator wipe replay",
            "Use the game's own held death-warp request when a spectator is released on a wipe; keeps emblems, storage and Resurrect nodes.",
            ModSettingInput.Toggle, "1", HostAuthoritative: true),
        new("boss_expel", "GAMEPLAY", "Boss rest expels spectators",
            "When the host rests at an idol during a boss fight, send waiting spectators to their own idol too.",
            ModSettingInput.Toggle, "0", HostAuthoritative: true),
        new("enemy_damage_scaling", "GAMEPLAY", "Enemy damage scaling",
            "Extra damage enemies and bosses deal, in percent (0 = base game). The host's value applies to everyone.",
            ModSettingInput.Number, "0", 0, 1000, HostAuthoritative: true),
        new("friendly_fire", "GAMEPLAY", "Friendly fire",
            "Players can lock on to each other and hurt each other. The host's value applies to everyone.",
            ModSettingInput.Toggle, "0", HostAuthoritative: true),
        new("pvp_hit_action", "GAMEPLAY", "PvP hit action",
            "Value written to the game's hit-action table (0-7; 0 = no damage between players, 2 = damage applied).",
            ModSettingInput.Number, "2", 0, 7, HostAuthoritative: true),
        new("scaling_count", "GAMEPLAY", "Scaling player count",
            "With 3+ players: session = every connected player counts for scaling; block = only players in the host's map area.",
            ModSettingInput.Choice, "session",
            Choices: new[]
            {
                new ModSettingChoice("session", "All connected players"),
                new ModSettingChoice("block", "Players in the host's area")
            }, HostAuthoritative: true),
        new("merge_quests", "GAMEPLAY", "Keep NPC quest progress",
            "When co-op ends, keep NPC quest progress made in the host's world (0 = off, 1 = per NPC, 2 = coarser whole-area state).",
            ModSettingInput.Choice, "1",
            Choices: new[]
            {
                new ModSettingChoice("0", "Off"),
                new ModSettingChoice("1", "Per NPC"),
                new ModSettingChoice("2", "Whole map areas")
            }),
        new("own_world_mode", "GAMEPLAY", "Own world after co-op",
            "Joiner: auto keeps the shared world as yours when your own world had nothing the host's lacked; mirror or merge force a mode.",
            ModSettingInput.Choice, "auto",
            Choices: new[]
            {
                new ModSettingChoice("auto", "Decide automatically"),
                new ModSettingChoice("mirror", "Keep the shared world"),
                new ModSettingChoice("merge", "Own world + session progress")
            }),
        new("share_resurrect_unlock", "GAMEPLAY", "Share Resurrect unlocks",
            "After a Resurrect, the next one unlocks for everybody when any player lands a deathblow or kill.",
            ModSettingInput.Toggle, "1", HostAuthoritative: true),
        new("stealth_window_m", "GAMEPLAY", "Stealth AI window",
            "Enemies approached from behind or above within this many metres run on your own machine's AI (0-40).",
            ModSettingInput.Number, "15", 0, 40, HostAuthoritative: true),
        new("party_hp_position", "DISPLAY", "Party HP bar position",
            "Where the other players' health bars are drawn.", ModSettingInput.Choice, "head",
            Choices: new[]
            {
                new ModSettingChoice("head", "Under the name tag"),
                new ModSettingChoice("left", "List on the left"),
                new ModSettingChoice("top", "List at the top left")
            }),
        new("party_hp_content", "DISPLAY", "Party HP bar content",
            "What the other players' health bars show.", ModSettingInput.Choice, "name_hp",
            Choices: new[]
            {
                new ModSettingChoice("name_hp", "Name and HP bar"),
                new ModSettingChoice("hp", "HP bar only"),
                new ModSettingChoice("hp_numbers", "HP bar and numbers")
            }),
        new("native_session_max_players", "ADVANCED", "Native session player limit",
            "The native session runs while your world has at most this many players (2-6); with more, the mod's own enemy sync is used.",
            ModSettingInput.Number, "6", 2, 6, RequiresRestart: true, HostAuthoritative: true),
        new("packet_guard", "ADVANCED", "Packet guard",
            "Check incoming game packets: 0 = off, 1 = drop malformed packets and log, 2 = also remove a client after repeated malformed packets.",
            ModSettingInput.Choice, "0",
            Choices: new[]
            {
                new ModSettingChoice("0", "Off"),
                new ModSettingChoice("1", "Drop and log malformed packets"),
                new ModSettingChoice("2", "Drop, log, and remove repeat offenders")
            }, HostAuthoritative: true)
    };

    private static readonly Dictionary<string, ModSettingDefinition> ByKey =
        All.ToDictionary(d => d.Key, StringComparer.OrdinalIgnoreCase);

    public static bool TryGet(string key, out ModSettingDefinition definition) =>
        ByKey.TryGetValue(key, out definition!);

    /// <summary>
    /// Value the launcher shows and writes when the INI has no entry for a setting.
    /// Catalog defaults are the launcher's verified values; they differ from the mod's shipped
    /// template where that template is known to be wrong (easy_talk_prompt ships as 1 and hides
    /// the talk prompt in v1.0.11-beta). Cracked installs additionally pin native_session off:
    /// they have no SteamClient023 interface for the game's own session, while the mod defaults
    /// it to on - and a mismatch between the two PCs ends the session (SettingOff).
    /// </summary>
    public static string EffectiveDefault(ModSettingDefinition definition, bool crackedInstall) =>
        crackedInstall && definition.Key.Equals("native_session", StringComparison.OrdinalIgnoreCase)
            ? "0"
            : definition.DefaultValue;

    public static IReadOnlyList<ModSettingDefinition> ForSection(string section) =>
        All.Where(d => string.Equals(d.Section, section, StringComparison.OrdinalIgnoreCase)).ToList();

    public static bool TryNormalize(ModSettingDefinition definition, string? raw, out string normalized, out string? error)
    {
        normalized = definition.DefaultValue;
        error = null;
        var value = (raw ?? string.Empty).Trim();

        if (definition.Input == ModSettingInput.Toggle)
        {
            if (value is "" or "0" or "1")
            {
                normalized = value == "1" ? "1" : "0";
                if (value == string.Empty)
                {
                    normalized = definition.DefaultValue == "1" ? "1" : "0";
                }

                return true;
            }

            if (bool.TryParse(value, out var flag))
            {
                normalized = flag ? "1" : "0";
                return true;
            }

            error = $"{definition.Key} must be 0 or 1.";
            return false;
        }

        if (definition.Input == ModSettingInput.Choice)
        {
            var choices = definition.Choices ?? Array.Empty<ModSettingChoice>();
            if (choices.Any(c => c.Value == value))
            {
                normalized = value;
                return true;
            }

            error = $"{definition.Key} must be one of {string.Join(", ", choices.Select(c => c.Value))}.";
            return false;
        }

        if (!double.TryParse(value, System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.InvariantCulture, out var number))
        {
            error = $"{definition.Key} must be a number.";
            return false;
        }

        if (number < definition.Minimum || number > definition.Maximum)
        {
            error = $"{definition.Key} must be between {definition.RangeLabel.Replace(" - ", " and ")}.";
            return false;
        }

        normalized = definition.AllowDecimals
            ? number.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
            : ((long)Math.Round(number)).ToString(System.Globalization.CultureInfo.InvariantCulture);
        return true;
    }
}

public static class ModIniKeys
{
    public const string Password = "password";
    public const string PlayerName = "player_name";
    public const string Transport = "transport";
    public const string UdpHostAddress = "udp_host_address";
    public const string UdpPort = "udp_port";
    public const string MaxPlayers = "max_players";
    public const string AutoConnect = "auto_connect";

    public static readonly IReadOnlySet<string> NetworkKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        Password, PlayerName, Transport, UdpHostAddress, UdpPort, MaxPlayers, AutoConnect
    };
}
