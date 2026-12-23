using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WebYT;
static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
#if DEBUG
        if (args.SequenceEqual(new[] { "--art" })) return Artwork.Generate();
        if (args.Length == 2 && args[0] == "--verify-release")
        {
            var log = new List<string>();
            try { VerifyRelease(log).GetAwaiter().GetResult(); return 0; }
            catch (Exception e) { log.Add(e.ToString()); return 1; }
            finally { File.WriteAllLines(args[1], log); }
        }
#endif
        if (args.FirstOrDefault() == "--apply-update") return SelfUpdate.Apply(args).GetAwaiter().GetResult();
        return Desktop(args);
    }

#if DEBUG
    static async Task VerifyRelease(List<string> log)
    {
        foreach (var p in Product.Catalog().Append(SelfUpdate.App))
        {
            p.Local = Windows.Detect(p);
            log.Add($"{p.Name} local = {p.Local}");
            var release = await Feed.Latest(p);
            log.Add($"Latest {release.Version} ({release.Bytes} bytes)");
            var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".msi");
            try
            {
                using var cancel = new CancellationTokenSource();
                cancel.Cancel();
                try
                {
                    await Feed.Fetch(p, release, path, new Progress<double>(), _ => Task.CompletedTask, cancel.Token);
                    throw new Exception("Cancelled transfer completed.");
                }
                catch (OperationCanceledException) { log.Add("PASS: download cancellation."); }
                var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var fetch = Feed.Fetch(p, release, path, new Progress<double>(), ct =>
                {
                    started.TrySetResult();
                    return resume.Task.WaitAsync(ct);
                }, default);
                await Task.WhenAny(started.Task, fetch);
                if (fetch.IsCompleted) { await fetch; throw new Exception("Transfer did not pause."); }
                resume.SetResult();
                await fetch;
                log.Add("PASS: real download paused, resumed and completed.");
                using var file = File.OpenRead(path);
                await Feed.Verify(p, release, file, default);
                log.Add("PASS: size, SHA-256, Authenticode, WebYT signer, MSI identity and version.");
                try { Windows.CheckPackage(path, p, new Version(0, 0, 0)); throw new Exception("Wrong version accepted."); }
                catch (InvalidDataException) { log.Add("PASS: incompatible version rejected."); }
                try { await Windows.VerifyPublisher(path, new string('0', 64)); throw new Exception("Wrong signer accepted."); }
                catch (InvalidDataException) { log.Add("PASS: unexpected publisher pin rejected."); }
                file.Position = 0;
                try { await Feed.Verify(p, release with { Sha256 = new string('0', 64) }, file, default); throw new Exception("Wrong hash accepted."); }
                catch (InvalidDataException) { log.Add("PASS: invalid checksum rejected."); }
            }
            finally { File.Delete(path); }
        }
    }

#endif
    static int Desktop(string[] args)
    {
        var app = new Application();
        if (args.Length == 2 && args[0] == "--preview")
        {
            app.Startup += async (_, _) =>
            {
                try { var w = new Shell(true); await w.Preview(args[1]); app.Shutdown(0); }
                catch (Exception e) { File.WriteAllText("preview-error.log", e.ToString()); app.Shutdown(1); }
            };
            return app.Run();
        }
        using var mutex = new Mutex(true, SelfUpdate.Instance, out var first);
        if (!first) { MessageBox.Show("WebYT Launcher is already open.", "WebYT Launcher"); return 0; }
        if (args.Length == 2 && args[0] == "--after-update" && Guid.TryParseExact(args[1], "N", out var id))
            app.Startup += async (_, _) => await SelfUpdate.Cleanup(id);
        return app.Run(new Shell());
    }
}
