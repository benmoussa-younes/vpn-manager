namespace VpnManager.Core.State;

public sealed record UserPreferences
{
    public static UserPreferences Default { get; } = new();

    public ThemePreference Theme { get; init; } = ThemePreference.System;

    public string? AccentKey { get; init; }
}
