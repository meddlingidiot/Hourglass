using Automation.Velopack;
using Avalonia;
using Velopack;

namespace Hourglass;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // Before Avalonia, and before anything else. Velopack's hooks — first run, update,
        // uninstall — are handled inside Run(), which then exits the process; started any later
        // and an install would flash a window on its way past, or miss the hook altogether.
        VelopackApp.Build().Run();
        VelopackBootstrapper.Startup("Hourglass", args);

        // One per session, and the second one leaves without a word: two hourglasses stacked on
        // the same spot, each with its own idea of how long is left, looks like a bug rather
        // than like two of it. Local\ is this logon session. Taken after the Velopack hooks, so
        // an install or an update running beside a copy that is already up is never turned away.
        using var single = new Mutex(initiallyOwned: true, @"Local\MeddlingIdiot.Hourglass", out var first);
        if (!first) return;

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
