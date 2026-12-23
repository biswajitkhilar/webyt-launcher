global using System.IO;
global using System.Net.Http;
global using System.Diagnostics;
global using System.Text.Json;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using System.Security.Cryptography;

namespace WebYT;

record Product(string Id, string Name, string Category, string Description, string Repository,
               Guid UpgradeCode, Guid Component, string Icon, string SignerSha256)
{
    public static Product[] Catalog()
    {
        using var stream = typeof(Product).Assembly.GetManifestResourceStream("WebYT.catalog.json")!;
        return JsonSerializer.Deserialize<Product[]>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }

    public string Releases => $"https://github.com/{Repository}/releases";
    public string FileName(Version v) => $"{Id}-{v}-windows-x64.msi";
    public string Download(Version v) => $"{Releases}/download/v{v}/{FileName(v)}";
    public Installation? Local { get; set; }
    public Release? Latest { get; set; }
    public string? Error { get; set; }
    public bool Newer => Local?.Version != null && Latest != null && Latest.Version > Local.Version;
    public bool CanUpdate => Newer && Local!.Managed;
    public string Status => Local?.Problem ?? (Local == null ? "Not installed" :
        Newer ? "Update available" : Error != null || Latest == null ? "Installed" :
        Latest.Version == Local.Version ? "Up to date" : "Newer build installed");
}

record Installation(Guid Code, Version? Version, string Path, string? Problem = null)
{
    public bool Managed => Problem == null && Code != Guid.Empty && Version != null;
    public bool Launchable => File.Exists(Path);
}
record Release(Version Version, long Bytes, string Sha256, string Notes, DateTime Date);

static class Feed
{
    static readonly HttpClient Client = new()
    {
        Timeout = TimeSpan.FromSeconds(30),
        DefaultRequestHeaders = { UserAgent = { new ProductInfoHeaderValue("WebYT-Launcher", SelfUpdate.Current.ToString()) } }
    };

    public static Release Parse(Product p, JsonElement data)
    {
        if (data.GetProperty("draft").GetBoolean() || data.GetProperty("prerelease").GetBoolean())
            throw new InvalidDataException("Only stable releases can be installed.");
        var tag = data.GetProperty("tag_name").GetString()!;
        if (!Regex.IsMatch(tag, @"^v\d+\.\d+\.\d+$") || !Version.TryParse(tag[1..], out var v) || tag != "v" + v)
            throw new InvalidDataException("Unrecognized release tag.");
        var asset = data.GetProperty("assets").EnumerateArray()
            .FirstOrDefault(a => a.GetProperty("name").GetString() == p.FileName(v));
        if (asset.ValueKind == JsonValueKind.Undefined)
            throw new InvalidDataException("The Windows installer is not available yet.");
        var size = asset.GetProperty("size").GetInt64();
        var digest = asset.TryGetProperty("digest", out var hash) ? hash.GetString() ?? "" : "";
        if (size <= 0 || size > 8L * 1024 * 1024 * 1024 || !Regex.IsMatch(digest, @"\Asha256:[a-fA-F0-9]{64}\z"))
            throw new InvalidDataException("Missing or invalid installer size or SHA-256 digest.");
        return new(v, size, digest[7..], data.GetProperty("body").GetString()?.Trim() ?? "",
            data.GetProperty("published_at").GetDateTime().ToLocalTime());
    }

    public static async Task<Release> Latest(Product p)
    {
        using var data = JsonDocument.Parse(await Client.GetStringAsync(
            $"https://api.github.com/repos/{p.Repository}/releases/latest"));
        var release = Parse(p, data.RootElement);
        var notes = release.Notes.Replace("*", "").Trim();
        if (notes == "" || notes.StartsWith("Full Changelog:", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                var markdown = await Client.GetStringAsync($"https://raw.githubusercontent.com/{p.Repository}/main/CHANGELOG.md", limit.Token);
                var section = ExtractNotes(markdown, p, release.Version);
                if (section != "") return release with { Notes = section };
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException) { }
        }
        return release;
    }

    internal static string ExtractNotes(string markdown, Product product, Version version)
    {
        var heading = "## " + product.Name + " " + version;
        var lines = markdown.Replace("\r", "").Split('\n');
        return string.Join("\n", lines.SkipWhile(line => line != heading && !line.StartsWith(heading + " ", StringComparison.OrdinalIgnoreCase))
            .Skip(1).TakeWhile(line => !line.StartsWith("## ")).Where(line => line.Trim().Length > 0 && !line.StartsWith("### "))
            .Select(line => line.StartsWith("- ") ? "•  " + line[2..] : line)).Trim();
    }

    public static async Task Fetch(Product p, Release release, string path,
        IProgress<double> progress, Func<CancellationToken, Task> wait, CancellationToken ct, Func<int>? limit = null)
    {
        var disk = new DriveInfo(Path.GetPathRoot(path)!);
        if (disk.AvailableFreeSpace < release.Bytes) throw new IOException("Free up space on " + disk.Name + " to download the installer.");
        using var response = await Client.GetAsync(p.Download(release.Version), HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        if (response.RequestMessage?.RequestUri?.Scheme != "https" ||
            (response.Content.Headers.ContentLength is long size && size != release.Bytes))
            throw new InvalidDataException("Unexpected download response.");
        await using var input = await response.Content.ReadAsStreamAsync(ct);
        await using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 131072, true);
        byte[] buffer = new byte[131072];
        long received = 0;
        var clock = Stopwatch.StartNew();
        var pacing = Stopwatch.StartNew();
        double due = 0;
        while (true)
        {
            await wait(ct);
            var speed = limit?.Invoke() ?? 0;
            double start = pacing.Elapsed.TotalMilliseconds;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(60));
            int count;
            try { count = await input.ReadAsync(buffer, timeout.Token); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new IOException("The download timed out. Retry to start again."); }
            if (count == 0) break;
            received += count;
            if (received > release.Bytes) throw new InvalidDataException("The installer exceeds the expected size.");
            await output.WriteAsync(buffer.AsMemory(0, count), ct);
            if (speed > 0)
            {
                due = Math.Max(due, start) + 1000d * count / (speed * 1048576d);
                var delay = due - pacing.Elapsed.TotalMilliseconds;
                if (delay >= 2) await Task.Delay(TimeSpan.FromMilliseconds(delay), ct);
            }
            else due = 0;
            if (clock.ElapsedMilliseconds > 100) { progress.Report((double)received / release.Bytes); clock.Restart(); }
        }
        if (received != release.Bytes) throw new InvalidDataException("Download incomplete.");
        progress.Report(1);
    }

    public static async Task Verify(Product p, Release release, FileStream file, CancellationToken ct)
    {
        if (file.Length != release.Bytes ||
           !Convert.ToHexString(await SHA256.HashDataAsync(file, ct)).Equals(release.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Installer checksum mismatch. Setup was blocked.");
        await Windows.VerifyPublisher(file.Name, p.SignerSha256);
        Windows.CheckPackage(file.Name, p, release.Version);
    }
}

class Settings
{
    public bool CheckOnStart { get; set; } = true;
    public bool AutoUpdate { get; set; }
    public bool Background { get; set; }
    public bool Alerts { get; set; } = true;
    public int CheckHours { get; set; } = 4;
    public int Bandwidth { get; set; }
    public bool KeepHistory { get; set; } = true;
    public HashSet<string> Excluded { get; set; } = new();
    public static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WebYT", "Launcher");
    static string FileName => Path.Combine(Root, "settings.json");
    public static Settings Load()
    {
        try
        {
            var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FileName));
            if (s?.Excluded == null) return new();
            if (s.CheckHours is not (1 or 4 or 12 or 24)) s.CheckHours = 4;
            if (s.Bandwidth is not (0 or 1 or 5 or 10 or 25)) s.Bandwidth = 0;
            return s;
        }
        catch { return new(); }
    }
    public void Save()
    {
        Directory.CreateDirectory(Root);
        File.WriteAllText(FileName + ".tmp", JsonSerializer.Serialize(this));
        File.Move(FileName + ".tmp", FileName, true);
    }
}
