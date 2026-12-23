using System.Windows;

namespace WebYT;

// The launcher has a different MSI family and release stream from the products it manages.
static class SelfUpdate
{
    internal const string Instance = @"Local\WebYTLauncher";
    internal static readonly Version Current = new(typeof(Program).Assembly.GetName().Version!.ToString(3));
    internal static readonly Product App = new("webyt-launcher", "WebYT Launcher", "Launcher",
        "Manage your WebYT software.", "biswajitkhilar/webyt-launcher",
        new("3D978323-1E91-4162-8A77-B08C00ABA117"), new("E64B3285-3C9D-4117-AAFA-B5BB52C4E78E"),
        "WebYT.png", "AA52871F99D4D0DA10C5031198446EB14B2FD04E2E3B46762991419E29FA2381");

    static string Host(Guid id) => Path.Combine(Settings.Root, $"UpdateHost-{id:N}.exe");
    internal static string Package(Guid id) => Path.Combine(Settings.Root, $"{id:N}.msi");
    static bool IsThisFile(string path) => string.Equals(path, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);

    internal static bool Ready(Installation? local, Version target) =>
        local is { Managed: true } && local.Version == Current && target > Current && IsThisFile(local.Path);

    // A copy outside the installation directory can wait for the GUI to exit and keep
    // the verified MSI locked for reading while Windows Installer replaces the GUI.
    internal static async Task Handoff(Guid id, Release release)
    {
        var before = Windows.Detect(App);
        if (!Ready(before, release.Version))
            throw new IOException("Open the installed WebYT Launcher from Start and check again.");
        var host = Host(id);
        File.Copy(before!.Path, host, false);
        try
        {
            using var held = File.OpenRead(host);
            await Windows.VerifyPublisher(host, App.SignerSha256);
            var start = new ProcessStartInfo(host) { UseShellExecute = false, WorkingDirectory = Settings.Root };
            foreach (var arg in new[]{"--apply-update",id.ToString("N"),Environment.ProcessId.ToString(),
                        release.Version.ToString(),release.Bytes.ToString(),release.Sha256})
                start.ArgumentList.Add(arg);
            using var helper = Process.Start(start) ?? throw new IOException("Could not start the updater.");
        }
        catch { TryDelete(host); throw; }
    }

    internal static void TryDelete(string file)
    {
        try { File.Delete(file); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    internal static async Task Cleanup(Guid id)
    {
        for (int n = 0; n < 15 && File.Exists(Host(id)); n++)
        {
            await Task.Delay(350);
            TryDelete(Host(id));
        }
    }

    internal static async Task<int> Apply(string[] args)
    {
        if (args.Length != 6 || !Guid.TryParseExact(args[1], "N", out var id) || !IsThisFile(Host(id)) ||
            !int.TryParse(args[2], out var pid) || !Version.TryParse(args[3], out var target) ||
            target <= Current || !long.TryParse(args[4], out var size) || args[5].Length != 64) return 2;
        var package = Package(id);
        bool restart = false;
        try
        {
            try
            {
                using var parent = Process.GetProcessById(pid);
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
                await parent.WaitForExitAsync(timeout.Token);
            }
            catch (ArgumentException) { /* parent already exited */ }
            // The named handle alone prevents another GUI from starting during setup.
            using var gate = new Mutex(false, Instance, out var first);
            if (!first) throw new IOException("Close WebYT Launcher before retrying.");
            restart = true;
            var before = Windows.Detect(App);
            if (before?.Managed != true || before.Version != Current)
                throw new IOException("The launcher installation changed. Check for updates again.");
            using var locked = File.OpenRead(package);
            await Feed.Verify(App, new Release(target, size, args[5], "", default), locked, default);
            var result = await Windows.Setup(App, before, package, target, auto: true);
            if (result != "Installed") { restart = false; MessageBox.Show(result, App.Name); }
        }
        catch (Exception e)
        {
            MessageBox.Show("The launcher update stopped.\n\n" + e.Message, App.Name, MessageBoxButton.OK, MessageBoxImage.Warning);
            return 1;
        }
        finally
        {
            TryDelete(package);
            if (restart)
            {
                try
                {
                    var after = Windows.Detect(App);
                    if (after?.Managed == true && (after.Version == target || after.Version == Current))
                    {
                        using var held = File.OpenRead(after.Path);
                        await Windows.VerifyPublisher(after.Path, App.SignerSha256);
                        var start = new ProcessStartInfo(after.Path) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(after.Path)! };
                        start.ArgumentList.Add("--after-update");
                        start.ArgumentList.Add(id.ToString("N"));
                        using var launched = Process.Start(start);
                    }
                }
                catch (Exception e) { MessageBox.Show("Could not reopen WebYT Launcher.\n\n" + e.Message, App.Name); }
            }
        }
        return 0;
    }
}
