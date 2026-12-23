using System.Windows;
using System.Windows.Shell;
using Forms = System.Windows.Forms;

namespace WebYT;

partial class Shell
{
    internal const string RestoreSignal = @"Local\WebYTLauncherRestore";
    Forms.NotifyIcon? tray;
    bool quitting;
    string? notified;
    public void RestoreWindow()
    {
        if (quitting || Dispatcher.HasShutdownStarted) return;
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    void ConfigureBackground()
    {
        if (preview) return;
        timer.Interval = TimeSpan.FromHours(settings.CheckHours);
        if (!settings.Background)
        {
            DisposeTray();
            return;
        }
        if (tray != null) return;
        using var stream = typeof(Shell).Assembly.GetManifestResourceStream("WebYT.Assets.WebYT.ico")!;
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Show WebYT Launcher", null, (_, _) => RestoreWindow());
        menu.Items.Add("Check for updates", null, async (_, _) => { RestoreWindow(); Go("Updates"); await Refresh(); });
        menu.Items.Add("Downloads", null, (_, _) => { RestoreWindow(); Go("Downloads"); });
        menu.Items.Add(new Forms.ToolStripSeparator());
        foreach (var product in catalog)
        {
            menu.Items.Add("Open " + product.Name, null, (_, _) =>
            {
                product.Local = Windows.Detect(product);
                if (product.Local?.Launchable == true && !tasks.Any(t => t.App == product && t.Active)) Open(product);
                else { RestoreWindow(); Go("All apps", product); }
            });
        }
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) =>
        {
            if (tasks.Any(t => t.Active)) { RestoreWindow(); Go("Downloads"); return; }
            quitting = true; Close();
        });
        tray = new Forms.NotifyIcon
        {
            Text = "WebYT Launcher",
            Icon = new System.Drawing.Icon(stream, 32, 32),
            ContextMenuStrip = menu,
            Visible = true
        };
        tray.DoubleClick += (_, _) => RestoreWindow();
        tray.BalloonTipClicked += (_, _) => { RestoreWindow(); Go("Activity"); };
    }
    void DisposeTray()
    {
        if (tray == null) return;
        tray.Visible = false;
        tray.ContextMenuStrip?.Dispose();
        tray.Icon?.Dispose();
        tray.Dispose(); tray = null;
    }
    void Alert(string title, string message)
    {
        if (settings.Alerts && !IsActive && tray != null)
        {
            try { tray.ShowBalloonTip(5500, title, message, Forms.ToolTipIcon.Info); }
            catch (System.ComponentModel.Win32Exception) {/* Shell notifications are optional. */}
        }
    }
    void TrackUpdates()
    {
        if (preview) return;
        var available = catalog.Where(p => p.CanUpdate).Select(p => p.Name + " " + p.Latest!.Version).ToList();
        if (LauncherUpgrade) available.Insert(0, "WebYT Launcher " + SelfUpdate.App.Latest!.Version);
        var label = string.Join(", ", available);
        if (label == "" || notified == label) return;
        notified = label;
        if (history.Items.FirstOrDefault(x => x.Kind == "Update available")?.Message != label)
            Remember("Update available", label);
        Alert("Updates available", label);
    }

    void InitBackground()
    {
        if (preview) return;
        TaskbarItemInfo = new TaskbarItemInfo();
        try { ConfigureBackground(); }
        catch (Exception e) { TrayFailure(e); }
        Loaded += async (_, _) =>
        {
            timer.Start();
            if (Environment.GetCommandLineArgs().Skip(1).FirstOrDefault() == "--after-update" &&
               SelfUpdate.App.Local?.Version == SelfUpdate.Current &&
               history.Items.FirstOrDefault() is { Kind: "Installer verified" } entry && entry.Message == SelfUpdate.App.Name + " " + SelfUpdate.Current)
                Remember("Installed", entry.Message);
            if (settings.CheckOnStart || settings.AutoUpdate) await Refresh(true);
        };
        timer.Tick += async (_, _) => { if (settings.AutoUpdate || settings.Background) await Refresh(true); };
        Closed += (_, _) => { timer.Stop(); DisposeTray(); };
    }

    void TrayFailure(Exception e)
    {
        DisposeTray();
        settings.Background = false;
        MessageBox.Show(this, "Could not start the tray icon. The launcher will close normally.\n" + e.Message, Title);
    }

    void ProgressOnTaskbar(Job? job)
    {
        if (TaskbarItemInfo == null) return;
        TaskbarItemInfo.ProgressState = job == null ? TaskbarItemProgressState.None :
            job.Pause != null ? TaskbarItemProgressState.Paused : job.State == "Downloading" ?
                TaskbarItemProgressState.Normal : TaskbarItemProgressState.Indeterminate;
        TaskbarItemInfo.ProgressValue = job?.Fraction ?? 0;
    }
}
