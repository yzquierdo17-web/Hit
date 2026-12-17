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
        using var single = new Mutex(true, "Hilt.SaberPlus.SingleInstance", out bool first);
        if (!first) { MessageBox.Show("Hilt is already running — check the tray (near the clock).", "Hilt"); return 0; }

        if (!File.Exists(Path.Combine(AppContext.BaseDirectory, "SDL3.dll")))
        {
            MessageBox.Show("SDL3.dll is missing next to Hilt.exe. Run bootstrap.ps1 or download the release zip again.", "Hilt");
            return 1;
        }

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Theme.Apply(app);
        app.DispatcherUnhandledException += (_, e) =>
        {
            File.AppendAllText(Path.Combine(Path.GetDirectoryName(AppSettings.FilePath)!, "crash.log"), $"{DateTime.Now:s} {e.Exception}\n\n");
            MessageBox.Show("Something went wrong: " + e.Exception.Message + "\n(Details in %AppData%\\Hilt\\crash.log)", "Hilt");
            e.Handled = true;
        };

        var settings = AppSettings.Load();
        var store = new ProfileStore();
        store.Load();

        var rt = new HiltRuntime(settings, store, type => new ViGEmPad(type));
        var win = new MainWindow(rt);
        rt.Start();
        bool minimized = settings.StartMinimized || args.Contains("--minimized");
        if (!minimized) win.Show();
        return app.Run();
    }
}
