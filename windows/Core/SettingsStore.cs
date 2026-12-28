using System.Text.Json;

namespace PhonePad;

/// <param name="FirewallRuleFor">Executable path the firewall rule was last added for.</param>
public sealed record AppSettings(
    TranslatorSettings Translator, string? FirewallRuleFor, string Orientation = "auto", bool TapToClick = true, bool ScrollInertia = false,
    double ScrollInertiaStrength = 0.5)
{
    public static AppSettings Default { get; } = new(TranslatorSettings.Default, null);
}

public static class Orientations
{
    public static readonly string[] All = ["auto", "portrait", "landscape", "portraitReverse", "landscapeReverse"];
}

public static class SettingsStore
{
    public static AppSettings Load(string path)
    {
        try
        {
            if (File.Exists(path) &&
                JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path)) is { Translator: not null } loaded)
                return Clamp(loaded);
        }
        catch (JsonException) { }
        return AppSettings.Default;
    }

    public static void Save(string path, AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, JsonSerializer.Serialize(Clamp(settings)));
    }

    private static AppSettings Clamp(AppSettings s) => s with
    {
        Translator = s.Translator with
        {
            ScrollSpeed = Math.Clamp(s.Translator.ScrollSpeed, 0.25, 3),
            PointerSensitivity = Math.Clamp(s.Translator.PointerSensitivity, 0.5, 5),
            VerticalSensitivity = s.Translator.VerticalSensitivity is { } v ? Math.Clamp(v, 0.5, 5) : null,
        },
        Orientation = Orientations.All.Contains(s.Orientation) ? s.Orientation : "auto",
    };
}
