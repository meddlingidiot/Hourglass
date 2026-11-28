using Hourglass;

namespace Hourglass.UnitTests;

/// <summary>
/// The settings file. It is hand-editable, so what matters is that nothing in it can stop the
/// hourglass starting: a missing file is written out, a broken one is left for its owner to fix,
/// and numbers outside what the window can do are brought back inside.
/// </summary>
public sealed class GlassConfigTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "HourglassTests", Guid.NewGuid().ToString("N"));

    private string File(string name = "hourglass.json") => Path.Combine(_folder, name);

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void A_missing_file_gives_the_defaults_and_writes_them_out()
    {
        var config = GlassConfig.Load(File());

        Assert.Equal(25, config.Minutes);
        Assert.Equal(200, config.Size);
        Assert.True(System.IO.File.Exists(File()));
    }

    [Fact]
    public void What_is_saved_is_what_comes_back()
    {
        var saved = new GlassConfig { Minutes = 50, Size = 320, Opacity = 0.6, ShowTime = false, Chime = false, Sand = "#123456", X = 40, Y = -12 };
        saved.Save(File());

        var loaded = GlassConfig.Load(File());

        Assert.Equal(50, loaded.Minutes);
        Assert.Equal(320, loaded.Size);
        Assert.Equal(0.6, loaded.Opacity);
        Assert.False(loaded.ShowTime);
        Assert.False(loaded.Chime);
        Assert.Equal("#123456", loaded.Sand);
        Assert.Equal(40, loaded.X);
        Assert.Equal(-12, loaded.Y);
    }

    [Fact]
    public void Hand_edited_numbers_are_brought_back_inside_what_the_window_can_do()
    {
        Directory.CreateDirectory(_folder);
        System.IO.File.WriteAllText(File(), """{ "Minutes": 100000, "Size": 3, "Opacity": 0 }""");

        var loaded = GlassConfig.Load(File());

        Assert.Equal(600, loaded.Minutes);
        Assert.Equal(90, loaded.Size);
        Assert.Equal(0.15, loaded.Opacity);
    }

    [Fact]
    public void A_broken_file_gives_the_defaults_and_is_left_alone_to_be_fixed()
    {
        Directory.CreateDirectory(_folder);
        const string halfEdited = """{ "Minutes": 30, "Size": """;
        System.IO.File.WriteAllText(File(), halfEdited);

        var loaded = GlassConfig.Load(File());

        Assert.Equal(25, loaded.Minutes);
        Assert.Equal(halfEdited, System.IO.File.ReadAllText(File()));
    }

    [Fact]
    public void A_reload_copies_every_setting_across()
    {
        var reloaded = new GlassConfig { Minutes = 10, Size = 150, Opacity = 0.4, ShowTime = false, Chime = false, Sand = "#1", Frame = "#2", Glass = "#3", X = 5, Y = 6 };
        var live = new GlassConfig();

        live.CopyFrom(reloaded);

        Assert.Equivalent(reloaded, live);
    }
}
