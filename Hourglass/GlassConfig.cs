using System.Text.Json;
using System.Text.Json.Serialization;

namespace Hourglass;

/// <summary>
/// The hourglass, read from a JSON file the user can edit. Written out with the defaults the
/// first time it is missing, so "where do I change the sand" has an answer that does not involve
/// rebuilding anything.
/// </summary>
/// <remarks>
/// Kept in AppData rather than beside the executable: the executable lives under <c>bin</c>,
/// which a rebuild is entitled to delete.
/// </remarks>
public sealed class GlassConfig
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "MeddlingIdiot.Hourglass", "hourglass.json");

    /// <summary>How long a full glass takes. A pomodoro, unless told otherwise.</summary>
    public double Minutes { get; set; } = 25;

    /// <summary>How tall the hourglass is, in logical pixels.</summary>
    public double Size { get; set; } = 200;

    /// <summary>0 to 1: how solid the whole thing is.</summary>
    public double Opacity { get; set; } = 1.0;

    /// <summary>The time left, written underneath.</summary>
    public bool ShowTime { get; set; } = true;

    /// <summary>Make a noise when the sand runs out.</summary>
    public bool Chime { get; set; } = true;

    /// <summary>Any hex Avalonia can parse — <c>#E9B44C</c>, <c>#CCE9B44C</c>.</summary>
    public string Sand { get; set; } = "#E9B44C";

    /// <summary>The caps and the posts.</summary>
    public string Frame { get; set; } = "#7B4B2A";

    /// <summary>The edge of the glass.</summary>
    public string Glass { get; set; } = "#DCE9F8";

    /// <summary>
    /// Where the window was left, in physical pixels. Null until it has been moved, which means
    /// "the corner of the main screen".
    /// </summary>
    public int? X { get; set; }

    public int? Y { get; set; }

    public static GlassConfig Load(string? path = null)
    {
        var file = path ?? DefaultPath;

        try
        {
            if (File.Exists(file))
            {
                var loaded = JsonSerializer.Deserialize<GlassConfig>(File.ReadAllText(file), Json);
                if (loaded is not null) return loaded.Tidied();
            }
        }
        catch
        {
            // A file somebody has half-edited is not a reason to refuse to start. Fall through
            // to the defaults, and leave the file alone so their edit is still there to fix.
            return new GlassConfig();
        }

        var fresh = new GlassConfig();
        fresh.Save(file);
        return fresh;
    }

    public void Save(string? path = null)
    {
        var file = path ?? DefaultPath;

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, JsonSerializer.Serialize(this, Json));
        }
        catch
        {
            // A desk toy that cannot write its settings still tells the time.
        }
    }

    public void CopyFrom(GlassConfig other)
    {
        Minutes = other.Minutes;
        Size = other.Size;
        Opacity = other.Opacity;
        ShowTime = other.ShowTime;
        Chime = other.Chime;
        Sand = other.Sand;
        Frame = other.Frame;
        Glass = other.Glass;
        X = other.X;
        Y = other.Y;
    }

    /// <summary>Hand-edited numbers, brought back inside what the window can actually do.</summary>
    private GlassConfig Tidied()
    {
        Minutes = double.IsFinite(Minutes) ? Math.Clamp(Minutes, 0.05, 600) : 25;
        Size = double.IsFinite(Size) ? Math.Clamp(Size, 90, 900) : 200;
        Opacity = double.IsFinite(Opacity) ? Math.Clamp(Opacity, 0.15, 1) : 1;
        return this;
    }
}
