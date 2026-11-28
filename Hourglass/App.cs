using System.Diagnostics;
using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;

namespace Hourglass;

/// <summary>
/// Wires the parts together: the scene is the hourglass, the window is the hand on it, and the
/// tray is everything else.
/// </summary>
/// <remarks>
/// The scene and its clock live here rather than in the window, so putting the hourglass away
/// from the tray does not stop the sand — a pomodoro that paused whenever it was out of sight
/// would be missing the point.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class App : Application
{
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private TimeSpan _lastLap;

    private GlassConfig _config = new();
    private GlassScene _scene = new();
    private GlassWindow? _window;
    private GlassTray? _tray;
    private DispatcherTimer? _heartbeat;

    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // The window is closed and reopened by the tray, and there is no other — on the
            // default setting, putting the hourglass away would quit the whole thing.
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            _config = GlassConfig.Load();
            _scene = new GlassScene { Duration = TimeSpan.FromMinutes(_config.Minutes) };

            _scene.RanOut += () =>
            {
                if (_config.Chime) GlassNative.Chime();

                // Brought back out if it had been put away: the whole job of the thing is to be
                // noticed at exactly this moment.
                ShowGlass();
                _tray?.ShowState();
            };
            _scene.Shaken += () => _tray?.ShowState();

            WindowsStartup.Refresh();

            _tray = new GlassTray(_config, _scene)
            {
                IsShowing = () => _window is not null,
                OnSetShowing = showing =>
                {
                    if (showing) ShowGlass();
                    else HideGlass();
                },
                OnConfigChanged = ApplyConfig,
                OnReloadConfig = () =>
                {
                    _config.CopyFrom(GlassConfig.Load());
                    ApplyConfig();
                },
                OnQuit = () => desktop.Shutdown(),
            };

            ShowGlass();

            // Once a second: the tooltip, and — while the window is put away and not doing it
            // sixty times a second itself — the sand.
            _heartbeat = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _heartbeat.Tick += (_, _) =>
            {
                if (_window is null) _scene.Advance(Lap());
                _tray?.ShowState();
            };
            _heartbeat.Start();

            desktop.Exit += (_, _) =>
            {
                _heartbeat?.Stop();
                _tray?.Dispose();
            };
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>
    /// The time since anybody last asked. One clock for whoever is currently advancing the
    /// scene, so that handing over between the window and the heartbeat neither loses a second
    /// nor counts one twice.
    /// </summary>
    private TimeSpan Lap()
    {
        var now = _clock.Elapsed;
        var elapsed = now - _lastLap;
        _lastLap = now;
        return elapsed;
    }

    private void ApplyConfig()
    {
        _scene.Duration = TimeSpan.FromMinutes(_config.Minutes);
        _window?.ApplyConfig();
        _tray?.ShowState();
    }

    private void ShowGlass()
    {
        if (_window is not null) return;

        _window = new GlassWindow(_config, _scene, Lap);
        _window.DurationChanged += (_, _) => _tray?.ShowState();
        _window.Show();
        _tray?.ShowState();
    }

    private void HideGlass()
    {
        _window?.Close();
        _window = null;
        _tray?.ShowState();
    }
}
