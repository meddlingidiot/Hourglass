using System.Diagnostics;
using System.Runtime.Versioning;
using Avalonia.Controls;
using Avalonia.Platform;

namespace Hourglass;

/// <summary>
/// The mascot in the notification area, and the menu hanging off him: everything the hourglass
/// can be told that is not a click, a drag or a shake.
/// </summary>
/// <remarks>
/// Every setting in <see cref="GlassConfig"/> that can be changed while the thing is running is
/// reachable from here, and each change is written straight back to the file, so the menu and
/// the JSON are always the same settings.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class GlassTray : IDisposable
{
    private static readonly Uri IconUri = new("avares://Hourglass/Assets/MeddlingIdiot.ico");

    private readonly GlassConfig _config;
    private readonly GlassScene _scene;
    private readonly TrayIcon _tray;
    private readonly NativeMenuItem _status;
    private readonly NativeMenuItem _startPause;
    private readonly NativeMenuItem _showing;
    private readonly NativeMenuItem _startup;

    public GlassTray(GlassConfig config, GlassScene scene)
    {
        _config = config;
        _scene = scene;

        _status = new NativeMenuItem { Header = "Hourglass", IsEnabled = false };

        _startPause = Item("Start", () =>
        {
            _scene.Click();
            ShowState();
        });

        _showing = new NativeMenuItem
        {
            Header = "Hourglass on the desktop",
            ToggleType = MenuItemToggleType.CheckBox,
            IsChecked = true,
        };
        _showing.Click += (_, _) => SetShowing(!(IsShowing?.Invoke() ?? true));

        // Read from the registry every time it is shown: the user can turn this off in Task
        // Manager's Startup tab, and a tick remembering what we last wrote would be lying.
        _startup = Check("Start with Windows", WindowsStartup.IsEnabled, value => WindowsStartup.Set(value));

        var menu = BuildMenu();
        menu.Opening += (_, _) =>
        {
            _startup.IsChecked = WindowsStartup.IsEnabled();
            ShowState();
        };

        _tray = new TrayIcon
        {
            Icon = new WindowIcon(AssetLoader.Open(IconUri)),
            ToolTipText = "Hourglass",
            Menu = menu,
            IsVisible = true,
        };

        // A tray icon that does nothing at all when clicked reads as a hung one.
        _tray.Clicked += (_, _) => SetShowing(!(IsShowing?.Invoke() ?? true));

        // Registered with the application, not just created. Up to Avalonia 12.1 a TrayIcon
        // built in code put itself in the notification area on IsVisible alone; from 12.2 one
        // the application does not know about never gets a real icon behind it — no error, the
        // app runs, and the tray is simply empty, so a put-away hourglass could never be brought
        // back and the app could only be quit from Task Manager.
        TrayIcon.SetIcons(Avalonia.Application.Current!, [_tray]);
    }

    /// <summary>Whether the hourglass is currently on the desktop.</summary>
    public Func<bool>? IsShowing { get; set; }

    /// <summary>Put it out, or put it away. The sand keeps running either way.</summary>
    public Action<bool>? OnSetShowing { get; set; }

    /// <summary>A setting changed that the window has to go and look at again.</summary>
    public Action? OnConfigChanged { get; set; }

    /// <summary>Re-read the file, for colours changed by hand.</summary>
    public Action? OnReloadConfig { get; set; }

    public Action? OnQuit { get; set; }

    /// <summary>Say how long is left, in the tooltip and at the top of the menu.</summary>
    public void ShowState()
    {
        var left = _scene.Remaining;
        var time = $"{(int)left.TotalMinutes}:{left.Seconds:00}";
        var empty = left <= TimeSpan.Zero;

        var text = _scene.Finished ? "Time's up"
            : _scene.Running ? $"{time} left"
            : empty ? "Run out — turn it over"
            : $"{time} — waiting";

        _status.Header = text;
        _startPause.Header = _scene.Running ? "Pause" : empty ? "Turn it over and start" : "Start";
        _showing.IsChecked = IsShowing?.Invoke() ?? true;
        _tray.ToolTipText = $"Hourglass — {text}";
    }

    public void Dispose()
    {
        _tray.IsVisible = false;
        _tray.Dispose();
    }

    private void SetShowing(bool showing)
    {
        OnSetShowing?.Invoke(showing);
        _showing.IsChecked = IsShowing?.Invoke() ?? showing;
    }

    private NativeMenu BuildMenu() =>
    [
        _status,
        new NativeMenuItemSeparator(),
        _startPause,
        Item("Turn it over", () =>
        {
            _scene.Flip();
            ShowState();
        }),
        Item("Put the sand back", () =>
        {
            _scene.Reset();
            ShowState();
        }),
        new NativeMenuItemSeparator(),
        _showing,
        Submenu("How long",
            Minutes("5 minutes", 5),
            Minutes("10 minutes", 10),
            Minutes("15 minutes", 15),
            Minutes("25 minutes", 25),
            Minutes("30 minutes", 30),
            Minutes("45 minutes", 45),
            Minutes("50 minutes", 50),
            Minutes("An hour", 60)),
        Submenu("How big",
            Size("Small", 130),
            Size("Ordinary", 200),
            Size("Large", 300),
            Size("Hard to miss", 440)),
        Submenu("How solid",
            Opacity("Solid", 1.0),
            Opacity("Nearly solid", 0.8),
            Opacity("Half there", 0.5),
            Opacity("Barely there", 0.3)),
        Check("Show the time left", () => _config.ShowTime, value =>
        {
            _config.ShowTime = value;
            Changed();
        }),
        Check("Chime when it runs out", () => _config.Chime, value =>
        {
            _config.Chime = value;
            Changed();
        }),
        _startup,
        new NativeMenuItemSeparator(),
        Item("Edit the colours…", EditConfig),
        Item("Reload the file", () => OnReloadConfig?.Invoke()),
        new NativeMenuItemSeparator(),
        Item("Quit", () => OnQuit?.Invoke()),
    ];

    // ── the settings ──────────────────────────────────────────────────────────
    // Deliberately not here: where it stands. It is dragged there.

    private NativeMenuItem Minutes(string header, double minutes) =>
        Choice(header, () => Math.Abs(_config.Minutes - minutes) < 0.001, () =>
        {
            _config.Minutes = minutes;
            Changed();
        });

    private NativeMenuItem Size(string header, double size) =>
        Choice(header, () => Math.Abs(_config.Size - size) < 0.001, () =>
        {
            _config.Size = size;
            Changed();
        });

    private NativeMenuItem Opacity(string header, double opacity) =>
        Choice(header, () => Math.Abs(_config.Opacity - opacity) < 0.001, () =>
        {
            _config.Opacity = opacity;
            Changed();
        });

    private void Changed()
    {
        _config.Save();
        OnConfigChanged?.Invoke();
        ShowState();
    }

    // ── menu plumbing ─────────────────────────────────────────────────────────
    // Each option asks the config what it should look like when the menu opens rather than being
    // ticked once at startup: the file is editable by hand, reloadable from this very menu, and
    // the mouse wheel rewrites part of it.

    private static NativeMenuItem Item(string header, Action click)
    {
        var item = new NativeMenuItem { Header = header };
        item.Click += (_, _) => click();
        return item;
    }

    private static NativeMenuItem Submenu(string header, params NativeMenuItem[] items)
    {
        var menu = new NativeMenu();
        foreach (var item in items) menu.Add(item);

        void Retick()
        {
            foreach (var item in items)
                if (item.CommandParameter is Func<bool> isChosen)
                    item.IsChecked = isChosen();
        }

        foreach (var item in items) item.Click += (_, _) => Retick();
        menu.Opening += (_, _) => Retick();

        return new NativeMenuItem { Header = header, Menu = menu };
    }

    private static NativeMenuItem Choice(string header, Func<bool> isChosen, Action choose)
    {
        var item = new NativeMenuItem
        {
            Header = header,
            ToggleType = MenuItemToggleType.Radio,
            IsChecked = isChosen(),
            CommandParameter = isChosen,
        };

        item.Click += (_, _) => choose();
        return item;
    }

    private static NativeMenuItem Check(string header, Func<bool> isOn, Action<bool> set)
    {
        var item = new NativeMenuItem
        {
            Header = header,
            ToggleType = MenuItemToggleType.CheckBox,
            IsChecked = isOn(),
        };

        item.Click += (_, _) =>
        {
            set(!isOn());
            item.IsChecked = isOn();
        };

        return item;
    }

    /// <summary>Open <c>hourglass.json</c> in whatever the machine opens JSON with.</summary>
    private void EditConfig()
    {
        try
        {
            if (!File.Exists(GlassConfig.DefaultPath)) _config.Save();

            Process.Start(new ProcessStartInfo(GlassConfig.DefaultPath) { UseShellExecute = true });
        }
        catch
        {
            // No editor associated with .json, or the shell refused. Not worth a dialog.
        }
    }
}
