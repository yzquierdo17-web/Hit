using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using Hilt.Core.Model;
using Hilt.Core.Profiles;
using Hilt.Platform;

namespace Hilt.App;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--selftest") return SelfTest.Run(args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "selftest.txt"), args.Length > 2 ? args[2] : null);

        using var single = new Mutex(true, "Hilt.SaberPlus.SingleInstance", out bool first);
        if (!first) { MessageBox.Show("Spartan is already running — check the tray (near the clock).", "Spartan Controller Pro"); return 0; }

        if (!File.Exists(Path.Combine(AppContext.BaseDirectory, "SDL3.dll")))
        {
            MessageBox.Show("SDL3.dll is missing next to Hilt.exe. Run bootstrap.ps1 or download the release zip again.", "Spartan Controller Pro");
            return 1;
        }

        Taskbar.SetAppId();
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Theme.Apply(app);
        string? lastUiError = null;
        app.DispatcherUnhandledException += (_, e) =>
        {
            // Never pop a dialog over a game (it would steal focus and the game would stop reading the controller).
            try { File.AppendAllText(Path.Combine(Path.GetDirectoryName(AppSettings.FilePath)!, "crash.log"), $"{DateTime.Now:s} {e.Exception}\n\n"); } catch { }
            e.Handled = true;
            if (e.Exception.Message == lastUiError) return;
            lastUiError = e.Exception.Message;
            if (Application.Current?.MainWindow is MainWindow mw) mw.Notify("Spartan hit an error (saved to crash.log): " + e.Exception.Message);
        };

        var settings = AppSettings.Load();
        var store = new ProfileStore();
        store.Load();

        var rt = new HiltRuntime(settings, store, type => new ViGEmPad(type));
        var win = new MainWindow(rt);
        app.MainWindow = win;
        rt.Start();
        bool minimized = settings.StartMinimized || args.Contains("--minimized");
        if (!minimized) win.Show();
        return app.Run();
    }
}
