using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace WebYT;

partial class Shell
{
    void Add(UIElement element, int after = 0)
    {
        body.Children.Add(element);
        if (after > 0) body.Children.Add(Gap(0, after));
    }
    void Render()
    {
        nav.Children.Clear(); body.Children.Clear();
        var updates = catalog.Where(p => p.CanUpdate).ToArray();
        foreach (var (name, glyph, count) in new[]{("Home","\uE80F",0),("All apps","\uECA5",0),
            ("Installed","\uE73E",0),("Updates","\uE895",updates.Length+(LauncherUpgrade?1:0)),("Downloads","\uE896",tasks.Count(t=>t.Active)),("Activity","\uE81C",0)})
        {
            if (name == "Downloads")
            {
                nav.Children.Add(new Border { Margin = new Thickness(10, 13, 10, 15), Background = Paint(Line), Height = 1 });
            }
            var button = Btn(name, () => Go(name), glyph, page == name ? "active" : "nav");
            if (count != 0 && button.Content is StackPanel row)
            {
                row.Children.Add(Gap(11));
                row.Children.Add(T(count.ToString(), 13, Accent, true));
            }
            nav.Children.Add(button); nav.Children.Add(Gap(0, 4));
        }
        if (detail != null) { Details(detail); return; }
        var check = Btn(checking ? "Checking…" : "Check for updates", () => _ = Refresh(), "\uE72C", "", !checking);
        Add(Pair(T(page, 29, Bright, true), page is "Preferences" or "Activity" or "Downloads" ? Gap() : check), 22);
        if (catalog.Any(p => p.Error != null) && page is not ("Preferences" or "Downloads"))
        {
            var info = T("Couldn’t check all releases. You can still open installed apps.", 13, Gold);
            info.ToolTip = catalog.First(p => p.Error != null).Error;
            Add(Box(info, "#342922", 14), 16);
        }
        if (page is not ("Downloads" or "Activity") && tasks.LastOrDefault(t => t.Active || t.Stopped) is Job last && (last.Active || last == tasks.LastOrDefault()))
        {
            var label = last.App.Name + "  ·  " + (last.Active && last.Pause != null ? "Paused" : last.State);
            Add(Box(Pair(T(label, 13, last.Stopped ? Gold : Accent), Btn("View downloads", () => Go("Downloads"), "", "link")), Panel, 10, 10, Line), 16);
        }
        switch (page)
        {
            case "Home":
                if (LauncherUpgrade) LauncherCard();
                var featured = catalog[0];
                var hero = Stack(Row(Logo(featured.Icon, 56), Gap(16), Stack(T("FEATURED APP", 11, Gold, true),
                    Gap(0, 2), T(featured.Name, 29, Bright, true))), Gap(0, 15),
                    T(featured.Description, 15, "#CFD5E1"), Gap(0, 22),
                    Row(MainAction(featured), Gap(10), Btn("What's new", () => Go("Home", featured))));
                hero.MaxWidth = 324; hero.HorizontalAlignment = HorizontalAlignment.Left;
                var banner = Box(hero, Panel, 29, 17, Line);
                banner.Background = new ImageBrush(Bitmap("Studio.png")) { Stretch = Stretch.Fill };
                Add(banner, 28);
                Add(Pair(T("My apps", 20, Bright, true), Btn("View all apps   →", () => Go("All apps"), "", "link")), 12);
                var installed = catalog.Where(p => p.Local != null).ToArray();
                if (installed.Length == 0) Blank("No installed apps", "Install your first app from All apps.");
                foreach (var p in installed) Add(Card(p), 10);
                break;
            case "All apps":
                var filters = Row();
                foreach (var label in new[] { "All" }.Concat(catalog.Select(p => p.Category).Distinct()))
                {
                    filters.Children.Add(Btn(label, () => { category = label; Render(); }, "", category == label ? "active" : "bare"));
                    filters.Children.Add(Gap(6));
                }
                Add(filters, 18);
                var list = catalog.Where(p => (category == "All" || p.Category == category) &&
                    (p.Name + " " + p.Category + " " + p.Description).Contains(search.Text.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
                foreach (var p in list) Add(Card(p), 12);
                if (list.Length == 0) Blank("No matching apps", "Try a different search or category.");
                break;
            case "Installed":
                foreach (var p in catalog.Where(p => p.Local != null)) Add(Card(p), 12);
                if (catalog.All(p => p.Local == null)) Blank("No installed apps", "Browse All apps to get started.");
                break;
            case "Updates":
                LauncherCard();
                Add(T("App updates", 18, Bright, true), 12);
                if (updates.Length > 0)
                {
                    Add(Pair(T("Updates available for your apps", 15, Muted), Btn("Update all", () =>
                    {
                        foreach (var p in updates) Queue(p, false); Go("Downloads");
                    }, "", "primary")), 15);
                    foreach (var p in updates) Add(Card(p), 10);
                }
                else if (checking || catalog.Any(p => p.Latest == null || p.Local is { Managed: false }))
                    Blank(checking ? "Checking releases…" : "Update status unavailable", "Check for updates or review the app details.");
                else Blank("Apps are up to date", "Your installed WebYT apps have no pending stable updates.");
                foreach (var p in catalog.Where(p => p.Local != null && !p.CanUpdate)) Add(Card(p), 12);
                break;
            case "Activity": Activity(); break;
            case "Downloads": Transfers(); break;
            case "Preferences": Preferences(); break;
        }
        if (page is "Home" or "Installed" or "All apps" or "Updates")
        {
            var status = checking ? "Checking GitHub…" : lastCheck == null ? "No checks this session" :
                "Last checked " + lastCheck.Value.ToString("t");
            Add(Gap(0, 8));
            Add(Row(Glyph("\uE823", 13, Muted), Gap(7), T(status, 12, Muted), Gap(14), T("·", 14, Muted), Gap(14), T("Stable channel", 12, Muted)));
        }
    }
    void Blank(string title, string message) => Add(Box(Stack(T(title, 17, Bright, true), Gap(0, 5), T(message, 14, Muted)), Panel, 24, 12, Line), 14);
    static string Size(long bytes) => $"{bytes / 1048576d:0.#} MB";
    Button MainAction(Product p)
    {
        if (tasks.Any(t => t.App == p && t.Active)) return Btn("View progress", () => Go("Downloads"), "", "primary");
        if (p.CanUpdate) return Btn("Update", () => Queue(p, false, true), "\uE895", "primary");
        if (p.Local?.Launchable == true) return Btn("Open", () => Open(p), "\uE8A7", "primary");
        if (p.Local != null) return Btn("Manage", () => Go(page, p));
        if (p.Latest == null) return Btn(checking ? "Checking…" : "Check release", () => _ = Refresh(false, p), "", "primary", !checking);
        return Btn("Install", () => Queue(p, false, true), "\uE896", "primary");
    }

    Border Card(Product p)
    {
        var label = p.Local?.Version is Version v ? "v" + v : p.Latest != null ? "v" + p.Latest.Version : "";
        var meta = p.Category + (label != "" ? "   ·   " + label : "") + (p.Newer ? "  →  " + p.Latest!.Version : "");
        var app = Row(Logo(p.Icon, 46), Gap(14), Stack(T(p.Name, 16, Bright, true), Gap(0, 4), T(meta, 13, Muted)));
        var statusColor = p.Local?.Problem != null || p.Newer ? Gold : p.Status == "Up to date" ? Accent : Muted;
        var status = Row(new Border { Width = 7, Height = 7, CornerRadius = new CornerRadius(4), Background = Paint(statusColor) },
            Gap(8), T(p.Status, 13, statusColor), Gap(20));
        var actions = Row(status, MainAction(p), Gap(8), Symbol("App details and options", "\uE712", () => Go(page, p)));
        var card = Pair(app, actions);
        card.Cursor = System.Windows.Input.Cursors.Hand;
        card.Background = Brushes.Transparent;
        card.MouseLeftButtonUp += (_, e) => { if (!e.Handled) Go(page, p); };
        return Box(card, Panel, 19, 13, Line);
    }
    void Details(Product p)
    {
        var back = Btn(page, () => Go(page), "\uE72B", "bare"); back.HorizontalAlignment = HorizontalAlignment.Left; Add(back, 15);
        var options = Row();
        if (p.Newer && p.Local?.Launchable == true) { options.Children.Add(Btn("Open", () => Open(p))); options.Children.Add(Gap(10)); }
        if (p.Local is not { Launchable: false }) options.Children.Add(MainAction(p));
        Add(Pair(Row(Logo(p.Icon, 62), Gap(16), Stack(T(p.Name, 26, Bright, true), Gap(0, 4), T(p.Status, 14, Muted))), options), 20);
        var rel = p.Latest;
        var text = rel == null ? checking ? "Checking…" : "No release information. Check again when connected." :
            $"Version {rel.Version}   ·   {rel.Date:MMM d, yyyy}   ·   {Size(rel.Bytes)}   ·   Windows x64";
        var notes = rel?.Notes is { Length: > 0 } bodyText ? bodyText.Replace("**", "").Replace("### ", "").Replace("## ", "") :
            rel != null ? "See version history for release details." : p.Error ?? "";
        var noteBlock = T(notes, 14, "#CBD2DF"); noteBlock.LineHeight = 22;
        var releaseInfo = Stack(Pair(T("What's new", 19, Bright, true), Btn("Version history", () => External(p.Releases), "\uE8A7", "link")),
            T(text, 13, Muted), Gap(0, 13), noteBlock);
        Add(Box(releaseInfo, Panel, 22, 12, Line), 15);
        var tools = Row(Btn(checking ? "Checking…" : "Check for updates", () => _ = Refresh(false, p), "\uE72C", "", !checking));
        var info = Stack(T("Installation", 18, Bright, true), Gap(0, 12));
        if (p.Local is Installation local)
        {
            info.Children.Add(T("Installed version   " + (local.Version?.ToString() ?? "Unknown"), 14));
            info.Children.Add(Gap(0, 7)); info.Children.Add(T(local.Path, 13, Muted));
            InstallTools(p, local, info);
            if (local.Code != Guid.Empty)
            {
                tools.Children.Add(Gap(8)); tools.Children.Add(Btn("Repair", () => _ = Maintain(p, true)));
                if (local.Managed) { tools.Children.Add(Gap(8)); tools.Children.Add(Btn("Uninstall", () => _ = Maintain(p, false), "", "danger")); }
            }
        }
        else info.Children.Add(T("Choose the installation folder in Windows Setup.", 14, Muted));
        info.Children.Add(Gap(0, 16)); info.Children.Add(tools); Add(Box(info, Panel, 22, 12, Line));
    }
    void Preferences()
    {
        void Toggle(string title, string subtitle, bool on, Action<bool> change)
        {
            var switcher = Btn(on ? "On" : "Off", () =>
            {
                change(!on);
                try { settings.Save(); } catch (Exception e) { change(on); MessageBox.Show(this, e.Message, Title); }
                try { ConfigureBackground(); } catch (Exception e) { TrayFailure(e); }
                Render();
            }, "", on ? "primary" : "");
            switcher.Width = 69; System.Windows.Automation.AutomationProperties.SetName(switcher, title);
            var summary = Stack(T(title, 15, Bright, true), Gap(0, 6), T(subtitle, 13, Muted));
            summary.Margin = new Thickness(0, 0, 15, 0); Add(Box(Pair(summary, switcher), Panel, 20, 12, Line), 12);
        }
        void Options(string title, string subtitle, int[] options, int current, Action<int> change, Func<int, string> format)
        {
            var row = Row();
            foreach (var value in options)
            {
                row.Children.Add(Btn(format(value), () =>
                {
                    change(value);
                    try { settings.Save(); timer.Interval = TimeSpan.FromHours(settings.CheckHours); }
                    catch (Exception e) { change(current); MessageBox.Show(this, e.Message, Title); }
                    Render();
                }, "", current == value ? "primary" : ""));
                row.Children.Add(Gap(7));
            }
            Add(Box(Stack(T(title, 15, Bright, true), Gap(0, 6), T(subtitle, 13, Muted), Gap(0, 13), row), Panel, 20, 12, Line), 12);
        }
        Add(T("Background and downloads", 19, Bright, true), 14);
        Toggle("Keep running in the system tray", "Close the window to keep downloads and update checks running. Right-click the tray icon to exit.", settings.Background, b => settings.Background = b);
        Toggle("Desktop notifications", "Show update and transfer alerts while the tray icon is active and the window is in the background.", settings.Alerts, b => settings.Alerts = b);
        Options("Download limit", "Applies to new and active downloads.", [0, 1, 5, 10, 25], settings.Bandwidth, v => settings.Bandwidth = v, v => v == 0 ? "Unlimited" : v + " MB/s");
        Toggle("Save activity on this PC", "Remember the last 60 results. Clear saved entries from Activity.", settings.KeepHistory, b => settings.KeepHistory = b);
        Add(Gap(0, 12)); Add(T("Updates", 19, Bright, true), 14);
        LauncherCard();
        Toggle("Check on startup", "Look for new stable releases when the launcher opens.", settings.CheckOnStart, b => settings.CheckOnStart = b);
        Toggle("Automatic updates", "Check on startup and on schedule. Only update closed apps. Launcher restarts stay manual.", settings.AutoUpdate, b => settings.AutoUpdate = b);
        Options("Check interval", "Used while tray mode or automatic updates are enabled.", [1, 4, 12, 24], settings.CheckHours, v => settings.CheckHours = v, v => v == 1 ? "Hourly" : v + " hours");
        Add(Gap(0, 14)); Add(T("App preferences", 19, Bright, true), 12);
        foreach (var p in catalog)
            Toggle(p.Name, "Include this app when automatic updates are enabled.", !settings.Excluded.Contains(p.Id),
                b => { if (b) settings.Excluded.Remove(p.Id); else settings.Excluded.Add(p.Id); });
        Add(Gap(0, 9)); Add(T("WebYT Launcher " + SelfUpdate.Current + "    ·    Windows x64    ·    Stable releases", 13, Muted));
    }
    static bool LauncherUpgrade => SelfUpdate.App.Latest?.Version > SelfUpdate.Current;
    void LauncherCard()
    {
        var app = SelfUpdate.App;
        var release = app.Latest;
        var active = tasks.Any(t => t.Active && t.App == app);
        var ready = release != null && SelfUpdate.Ready(app.Local, release.Version);
        string state = checking ? "Checking for updates…" : app.Error != null ? "Couldn’t check GitHub. Try again." :
            release == null ? "Check for a newer version" : LauncherUpgrade ? $"Version {release.Version} available   ·   {Size(release.Bytes)}" :
            release.Version == SelfUpdate.Current ? "Up to date" : "Newer build installed";
        var status = T(state, 13, app.Error != null ? Gold : LauncherUpgrade ? Accent : Muted);
        if (app.Error != null) status.ToolTip = app.Error;
        Button action = active ? Btn("View progress", () => Go("Downloads")) :
            ready ? Btn("Update and restart", () => Queue(app, false, true), "\uE72C", "primary", !checking && !tasks.Any(t => t.Active)) :
            LauncherUpgrade ? Btn("Get installer", () => External(app.Releases + "/latest"), "\uE8A7") :
            Btn("Check", () => _ = Refresh(false, app), "\uE72C", "", !checking);
        var section = Stack(Pair(Row(Logo(app.Icon, 42), Gap(14), Stack(T("WebYT Launcher   " + SelfUpdate.Current, 16, Bright, true),
            Gap(0, 5), status)), action));
        if (LauncherUpgrade)
        {
            if (!ready)
            {
                section.Children.Add(Gap(0, 10));
                section.Children.Add(T("Start the installed copy from the Windows Start menu to use Update and restart.", 13, Gold));
            }
            if (!string.IsNullOrWhiteSpace(release!.Notes))
            {
                section.Children.Add(Gap(0, 12));
                var notes = T(release.Notes.Replace("**", ""), 13, Muted);
                notes.MaxHeight = 92;
                section.Children.Add(notes);
            }
        }
        section.Children.Add(Gap(0, 7));
        var history = Btn("Launcher release notes", () => External(app.Releases), "\uE8A7", "link");
        history.HorizontalAlignment = HorizontalAlignment.Left;
        section.Children.Add(history);
        Add(Box(section, Panel, 18, 12, Line), 20);
    }

    void Open(Product p)
    {
        try
        {
            if (Windows.Detect(p) != p.Local || p.Local?.Launchable != true) throw new IOException("Installation changed. Check for updates again.");
            Process.Start(new ProcessStartInfo(p.Local.Path) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(p.Local.Path)! });
        }
        catch (Exception e) { MessageBox.Show(this, e.Message, Title); }
    }
    void External(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception e) { MessageBox.Show(this, e.Message, Title); }
    }
}
