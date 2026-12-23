using System.Windows;
using System.Windows.Controls;

namespace WebYT;

record Entry(DateTimeOffset Time, string Kind, string Message, bool Failed);
class History
{
    readonly string file;
    public List<Entry> Items { get; private set; } = [];
    public string? Error { get; private set; }
    public History(string root)
    {
        file = Path.Combine(root, "activity.json");
        try
        {
            if (File.Exists(file))
                Items = JsonSerializer.Deserialize<List<Entry>>(File.ReadAllText(file))?
                    .Where(e => e is { Kind: not null, Message: not null }).Take(60).ToList() ?? [];
        }
        catch (Exception) { Error = "Saved activity could not be read."; }
    }
    public void Add(string kind, string message, bool failed = false)
    {
        Items.Insert(0, new(DateTimeOffset.Now, kind, message, failed));
        if (Items.Count > 60) Items.RemoveRange(60, Items.Count - 60);
        Save();
    }
    public void Clear() { Items.Clear(); Save(); }
    void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(Items));
            File.Move(file + ".tmp", file, true);
            Error = null;
        }
        catch (Exception) { Error = "Couldn’t save activity on this PC."; }
    }
}

partial class Shell
{
    readonly History history = new(Settings.Root);
    bool errorsOnly;
    void Remember(string kind, string message, bool failed = false)
    {
        if (settings.KeepHistory && !preview) history.Add(kind, message, failed);
    }
    void Record(Job job)
    {
        var description = job.App.Name + " " + (job.Target?.Version ?? job.Before?.Version);
        var state = job.State == "Cancelled" ? "Cancelled" : job.Stopped ? "Failed" : job.State;
        Remember(state, description, job.Stopped && state != "Cancelled");
        Alert(description, state);
    }
    void Activity()
    {
        var buttons = Row(Btn("All activity", () => { errorsOnly = false; Render(); }, "", !errorsOnly ? "active" : "bare"),
            Gap(5), Btn("Failed", () => { errorsOnly = true; Render(); }, "", errorsOnly ? "active" : "bare"));
        Add(Pair(buttons, Btn("Clear history", () =>
        {
            if (MessageBox.Show(this, "Clear the launcher activity history on this PC?", Title, MessageBoxButton.YesNo,
                MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes) { history.Clear(); Render(); }
        }, "\uE74D", "", history.Items.Count > 0)), 18);
        if (history.Error != null) Add(T(history.Error, 14, Gold), 12);
        if (!settings.KeepHistory) Add(T("Activity logging is off. Change it in Preferences.", 14, Muted), 14);
        var filtered = history.Items.Where(e => !errorsOnly || e.Failed).ToArray();
        if (filtered.Length == 0)
        {
            Blank(errorsOnly ? "No failures" : "No activity yet", "New releases, signature checks and installer results will appear here.");
            return;
        }
        foreach (var group in filtered.GroupBy(e => e.Time.LocalDateTime.Date))
        {
            Add(T(group.Key == DateTime.Today ? "Today" : group.Key.ToString("ddd, MMM d, yyyy"), 15, Muted, true), 9);
            foreach (var entry in group)
            {
                var icon = entry.Failed ? "\uE7BA" : entry.Kind == "Update available" ? "\uE895" : entry.Kind == "Cancelled" ? "\uE711" : "\uE73E";
                var badge = Box(Glyph(icon, 16, entry.Failed ? Gold : Accent), entry.Failed ? "#392C21" : "#1E3435", 10, 18);
                var message = Stack(T(entry.Kind, 15, Bright, true), Gap(0, 3), T(entry.Message, 13, Muted));
                var line = new DockPanel { Children = { Row(badge, Gap(14)), message } };
                Add(Box(Pair(line, T(entry.Time.LocalDateTime.ToString("t"), 13, Muted)), Panel, 15, 11, Line), 8);
            }
            Add(Gap(0, 12));
        }
    }

    readonly Dictionary<string, (Installation Local, string Text, bool Valid)> checks = new();
    readonly HashSet<string> verifying = new();

    async Task Inspect(Product p)
    {
        if (!verifying.Add(p.Id)) return;
        Render();
        try
        {
            var actual = Windows.Detect(p);
            if (actual == null || !actual.Launchable || actual != p.Local) throw new IOException("Check the installation again.");
            using var locked = File.OpenRead(actual.Path);
            await Windows.VerifyPublisher(actual.Path, p.SignerSha256);
            checks[p.Id] = (actual, $"WebYT signature verified   ·   {Size(locked.Length)}   ·   {DateTime.Now:t}", true);
            Remember("Signature verified", p.Name + " " + actual.Version);
        }
        catch (Exception)
        {
            if (p.Local != null) checks[p.Id] = (p.Local, "Couldn’t verify this executable. Check Windows trust or repair the installation.", false);
            Remember("Signature check failed", p.Name, true);
        }
        finally { verifying.Remove(p.Id); Render(); }
    }

    void InstallTools(Product p, Installation local, StackPanel info)
    {
        if (!local.Launchable) return;
        var busyHere = verifying.Contains(p.Id) || tasks.Any(t => t.Active && t.App == p);
        info.Children.Add(Gap(0, 15));
        info.Children.Add(Row(Btn(verifying.Contains(p.Id) ? "Verifying…" : "Verify signature", () => _ = Inspect(p), "\uEA18", "", !busyHere),
            Gap(9), Btn("Open folder", () =>
            {
                try
                {
                    if (Windows.Detect(p) != local) throw new IOException("Check the installation again.");
                    var start = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")) { UseShellExecute = false };
                    start.ArgumentList.Add(Path.GetDirectoryName(local.Path)!);
                    Process.Start(start);
                }
                catch (Exception e) { MessageBox.Show(this, e.Message, Title); }
            }, "\uE8B7")));
        if (checks.TryGetValue(p.Id, out var result) && result.Local == local)
        {
            info.Children.Add(Gap(0, 8));
            info.Children.Add(T(result.Text, 13, result.Valid ? Accent : Gold));
        }
    }
}
