using System.Windows;
using System.Windows.Controls;
namespace WebYT;
partial class Shell
{
    sealed class Job(Product app, Release? release, Installation? current, bool auto)
    {
        public readonly Product App = app;
        public readonly Release? Target = release;
        public readonly Installation? Before = current;
        public readonly bool Auto = auto;
        public readonly CancellationTokenSource Cancel = new();
        public string State = "Queued";
        public bool Active = true, Stopped, Retry, Installing;
        public TaskCompletionSource? Pause;
        public double Fraction;
        readonly Stopwatch clock = Stopwatch.StartNew();
        double baseline, rate;
        public void ResetRate() { baseline = Fraction; rate = 0; clock.Restart(); }
        public static string Speed(double bytesPerSecond, double remaining)
        {
            if (bytesPerSecond <= 0 || remaining <= 0) return "";
            var seconds = Math.Ceiling(remaining / bytesPerSecond);
            var eta = seconds < 60 ? $"{seconds} sec" : seconds < 3600 ? $"{Math.Ceiling(seconds / 60)} min" : $"{Math.Ceiling(seconds / 3600)} hr";
            var speed = bytesPerSecond < 1048576 ? $"{bytesPerSecond / 1024:0} KB/s" : $"{bytesPerSecond / 1048576:0.0} MB/s";
            return $"   ·   {speed}   ·   {eta} left";
        }
        public readonly ProgressBar Meter = new() { Height = 5, Minimum = 0, Maximum = 1, BorderThickness = new Thickness(0), Foreground = Paint(Accent), Background = Paint(Line) };
        public readonly TextBlock Label = T("", 13, Muted);
        public void Progress(double fraction)
        {
            Fraction = fraction;
            Meter.Value = fraction;
            if (Target == null) return;
            if (Pause == null && clock.Elapsed.TotalSeconds >= .45)
            {
                var sample = Target.Bytes * (fraction - baseline) / clock.Elapsed.TotalSeconds;
                rate = rate == 0 ? sample : rate * .65 + sample * .35;
                baseline = fraction;
                clock.Restart();
            }
            Label.Text = $"{fraction:P0}   ·   {Size((long)(Target.Bytes * fraction))} of {Size(Target.Bytes)}"
                + (Pause == null ? Speed(rate, Target.Bytes * (1 - fraction)) : "");
        }
        public Task Wait(CancellationToken ct) => Pause?.Task.WaitAsync(ct) ?? Task.CompletedTask;
    }
    readonly List<Job> tasks = [];
    bool busy;
    void Transfers()
    {
        var disk = new DriveInfo(Path.GetPathRoot(Settings.Root)!);
        if (disk.IsReady)
        {
            var usage = new ProgressBar
            {
                Value = 1 - (double)disk.AvailableFreeSpace / disk.TotalSize,
                Maximum = 1,
                Height = 6,
                BorderThickness = new Thickness(0),
                Background = Paint(Line),
                Foreground = Paint(disk.AvailableFreeSpace < 2L * 1024 * 1024 * 1024 ? Gold : Accent)
            };
            var cap = settings.Bandwidth == 0 ? "Unlimited" : settings.Bandwidth + " MB/s";
            Add(Box(Stack(Pair(T("Download drive   " + disk.Name, 15, Bright, true), T($"{disk.AvailableFreeSpace / 1073741824d:N1} GB free of {disk.TotalSize / 1073741824d:N1} GB", 13, Muted)),
                Gap(0, 14), usage, Gap(0, 10), Pair(T("Download limit   ·   " + cap, 13, Muted), Btn("Edit limit", () => Go("Preferences"), "", "link"))), Panel, 19, 12, Line), 16);
        }
        if (tasks.Count == 0) { Blank("No downloads yet", "Installs and updates from this session will appear here."); return; }
        foreach (var t in tasks.OrderByDescending(t => t.Active).ThenByDescending(t => tasks.IndexOf(t)))
        {
            var controls = Row();
            if (t.Active && !t.Installing)
            {
                if (t.State == "Downloading") controls.Children.Add(Btn(t.Pause != null ? "Resume" : "Pause", () =>
                {
                    if (t.Pause == null) t.Pause = new(TaskCreationOptions.RunContinuationsAsynchronously);
                    else { t.ResetRate(); t.Pause.SetResult(); t.Pause = null; }
                    t.Progress(t.Fraction); ProgressOnTaskbar(t); Render();
                }));
                controls.Children.Add(Gap(7));
                controls.Children.Add(Btn("Cancel", () =>
                {
                    t.Cancel.Cancel();
                    if (t.State == "Queued") { t.State = "Cancelled"; t.Active = false; t.Stopped = true; t.Retry = true; Record(t); }
                    Render();
                }, "", "danger", !t.Cancel.IsCancellationRequested));
            }
            else if (!t.Active && t.Retry)
                controls.Children.Add(Btn("Retry", () => Queue(t.App, false, true), "", "", !tasks.Any(x => x.Active && x.App == t.App)));
            var header = Pair(Row(Logo(t.App.Icon, 38), Gap(14),
                T(t.App.Name + (t.Target != null ? "   " + t.Target.Version : ""), 16, Bright, true)), controls);
            var card = Stack(header, Gap(0, 12), T(t.Pause != null && t.Active ? "Paused" : t.State, 14, t.Stopped ? Gold : t.Active ? Bright : Accent));
            if (t.Target != null && t.Active && t.State != "Queued")
            {
                if (t.Meter.Parent is StackPanel old) old.Children.Remove(t.Meter);
                if (t.Label.Parent is StackPanel previous) previous.Children.Remove(t.Label);
                card.Children.Add(Gap(0, 11)); card.Children.Add(t.Meter); card.Children.Add(Gap(0, 8)); card.Children.Add(t.Label);
            }
            Add(Box(card, Panel, 20, 12, Line), 12);
        }
    }
    void Queue(Product p, bool auto, bool show = false)
    {
        if (p.Latest == null || tasks.Any(t => t.App == p && t.Active) || p.Local != null && !p.CanUpdate) return;
        if (tasks.Any(t => t.Active && t.App == SelfUpdate.App)) { Go("Downloads"); return; }
        if (p == SelfUpdate.App)
        {
            if (auto || preview || busy || !SelfUpdate.Ready(p.Local, p.Latest.Version)) return;
        }
        else if (!auto && Windows.Running(p))
        {
            MessageBox.Show(this, $"Save your work and close {p.Name} before updating.", Title);
            return;
        }
        if (show && p.Local == null && MessageBox.Show(this,
            $"Download {p.Name} {p.Latest.Version} ({Size(p.Latest.Bytes)})?\n\nChoose the installation folder in Windows Setup.",
            Title, MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
        tasks.Add(new(p, p.Latest, p.Local, auto));
        if (show) Go("Downloads"); else Render();
        _ = ProcessQueue();
    }
    async Task ProcessQueue()
    {
        if (busy) return;
        busy = true;
        try
        {
            while (tasks.FirstOrDefault(j => j.Active) is Job j)
            {
                var p = j.App; var token = j.Cancel.Token; var target = j.Target!;
                var id = Guid.NewGuid();
                var path = SelfUpdate.Package(id);
                bool handedOff = false;
                try
                {
                    Directory.CreateDirectory(Settings.Root);
                    j.State = "Downloading"; j.Progress(0); Render();
                    j.ResetRate();
                    var progress = new Progress<double>(fraction => { if (j.Active && j.State == "Downloading") { j.Progress(fraction); ProgressOnTaskbar(j); } });
                    await Task.Run(() => Feed.Fetch(p, target, path, progress, j.Wait, token, () => settings.Bandwidth), token);
                    await j.Wait(token);
                    token.ThrowIfCancellationRequested();
                    j.Progress(1);
                    j.State = "Verifying installer"; ProgressOnTaskbar(j); Render();
                    using var locked = File.OpenRead(path);
                    await Task.Run(() => Feed.Verify(p, target, locked, token), token);
                    token.ThrowIfCancellationRequested();
                    if (j.Auto && (!settings.AutoUpdate || settings.Excluded.Contains(p.Id))) throw new OperationCanceledException();
                    j.State = "Windows Setup is running"; j.Installing = true; Render();
                    if (p == SelfUpdate.App)
                    {
                        await SelfUpdate.Handoff(id, target);
                        handedOff = true;
                        j.Active = false;
                        Remember("Installer verified", p.Name + " " + target.Version);
                        quitting = true;
                        timer.Stop();
                        Application.Current.Shutdown();
                        return;
                    }
                    j.State = await Windows.Setup(p, j.Before, path, target.Version, j.Auto);
                }
                catch (OperationCanceledException) { j.State = "Cancelled"; j.Stopped = true; j.Retry = true; }
                catch (Exception e) { j.State = "Stopped · " + e.Message; j.Stopped = true; j.Retry = true; }
                finally
                {
                    j.Active = false;
                    j.Pause = null;
                    if (!handedOff)
                    {
                        ProgressOnTaskbar(null);
                        checks.Remove(p.Id);
                        Record(j);
                        SelfUpdate.TryDelete(path);
                        p.Local = Windows.Detect(p); Render();
                    }
                }
            }
        }
        finally { busy = false; }
    }
    async Task Maintain(Product p, bool repair)
    {
        if (busy || p.Local == null) { MessageBox.Show(this, "Wait for the current installation to finish.", Title); return; }
        var action = repair ? "Repair" : "Uninstall";
        if (MessageBox.Show(this, $"{action} {p.Name} {p.Local.Version} using Windows Installer?", Title, MessageBoxButton.YesNo,
            MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        busy = true;
        var job = new Job(p, null, p.Local, false) { State = action + " in progress", Installing = true };
        tasks.Add(job); Go("Downloads");
        try { job.State = await Windows.Setup(p, p.Local, null, p.Local.Version, repair: repair); }
        catch (OperationCanceledException) { job.State = "Cancelled"; job.Stopped = true; }
        catch (Exception e) { job.State = e.Message; job.Stopped = true; }
        finally { job.Active = false; busy = false; checks.Remove(p.Id); Record(job); p.Local = Windows.Detect(p); Render(); _ = ProcessQueue(); }
    }
}
