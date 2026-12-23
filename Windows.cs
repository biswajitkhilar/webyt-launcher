using Microsoft.Win32;
using System.Text;
using System.Runtime.InteropServices;

namespace WebYT;

static class Windows
{
    [DllImport("msi.dll", CharSet = CharSet.Unicode)] static extern uint MsiEnumRelatedProducts(string upgrade, uint reserved, uint index, StringBuilder product);
    [DllImport("msi.dll", CharSet = CharSet.Unicode)] static extern uint MsiGetProductInfo(string product, string prop, StringBuilder value, ref uint size);
    [DllImport("msi.dll", CharSet = CharSet.Unicode)] static extern int MsiGetComponentPath(string product, string component, StringBuilder value, ref uint size);
    [DllImport("msi.dll", CharSet = CharSet.Unicode)] static extern uint MsiOpenDatabase(string path, IntPtr mode, out uint db);
    [DllImport("msi.dll", CharSet = CharSet.Unicode)] static extern uint MsiDatabaseOpenView(uint db, string sql, out uint view);
    [DllImport("msi.dll")] static extern uint MsiViewExecute(uint view, uint record);
    [DllImport("msi.dll")] static extern uint MsiViewFetch(uint view, out uint record);
    [DllImport("msi.dll", CharSet = CharSet.Unicode)] static extern uint MsiRecordGetString(uint record, uint field, StringBuilder value, ref uint size);
    [DllImport("msi.dll")] static extern uint MsiCloseHandle(uint handle);

    static string Key(Guid id) => id.ToString("B").ToUpperInvariant();
    static string Info(string code, string prop)
    {
        uint size = 1024;
        var value = new StringBuilder((int)size);
        return MsiGetProductInfo(code, prop, value, ref size) == 0 ? value.ToString() : "";
    }

    public static Installation? Detect(Product p)
    {
        var found = new List<Installation>();
        var code = new StringBuilder(39);
        for (uint i = 0; ; i++)
        {
            uint result = MsiEnumRelatedProducts(Key(p.UpgradeCode), 0, i, code);
            if (result == 259) break;
            if (result != 0) return new(Guid.Empty, null, "", "Check Windows Installer");
            var key = code.ToString();
            uint size = 32768;
            var file = new StringBuilder((int)size);
            MsiGetComponentPath(key, Key(p.Component), file, ref size);
            var path = file.ToString();
            Version.TryParse(Info(key, "VersionString"), out var v);
            bool matches = Path.GetFileName(path).Equals(p.Id + ".exe", StringComparison.OrdinalIgnoreCase);
            found.Add(new(Guid.Parse(key), v, matches ? path : "",
                !matches || !File.Exists(path) ? "Repair needed" : v == null ? "Unknown version" : null));
        }
        if (found.Count > 1) return new(Guid.Empty, null, "", "Multiple installations");
        if (found.Count == 1) return found[0];
        foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            using var reg = root.OpenSubKey(@"Software\" + p.Name);
            if (reg?.GetValue("InstallDir") is string dir && Path.IsPathFullyQualified(dir))
            {
                var exe = Path.Combine(dir, p.Id + ".exe");
                if (File.Exists(exe)) return new(Guid.Empty, null, exe, "Unmanaged installation");
            }
        }
        return null;
    }

    public static void CheckPackage(string path, Product p, Version expected)
    {
        if (MsiOpenDatabase(path, IntPtr.Zero, out var db) != 0) throw new InvalidDataException("Cannot read the MSI.");
        try
        {
            string Read(string property)
            {
                uint view = 0, row = 0, size = 512;
                var value = new StringBuilder((int)size);
                try
                {
                    if (MsiDatabaseOpenView(db, "SELECT `Value` FROM `Property` WHERE `Property` = '" + property + "'", out view) != 0 ||
                       MsiViewExecute(view, 0) != 0 || MsiViewFetch(view, out row) != 0 ||
                       MsiRecordGetString(row, 1, value, ref size) != 0)
                        throw new InvalidDataException("MSI identity unavailable.");
                    return value.ToString();
                }
                finally { if (row != 0) MsiCloseHandle(row); if (view != 0) MsiCloseHandle(view); }
            }
            if (!Guid.TryParse(Read("UpgradeCode"), out var id) || id != p.UpgradeCode ||
               !Version.TryParse(Read("ProductVersion"), out var v) || v != expected)
                throw new InvalidDataException("This package belongs to another app or version.");
        }
        finally { MsiCloseHandle(db); }
    }

    public static async Task VerifyPublisher(string path, string expected)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"))
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        start.Environment["WEBYT_PACKAGE"] = path;
        start.Environment["PSModulePath"] = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\Modules");
        start.ArgumentList.Add("-NoProfile");
        start.ArgumentList.Add("-NonInteractive");
        start.ArgumentList.Add("-Command");
        start.ArgumentList.Add("""
            $ErrorActionPreference='Stop'
            $s=Microsoft.PowerShell.Security\Get-AuthenticodeSignature -LiteralPath $env:WEBYT_PACKAGE
            if($s.Status -ne 'Valid' -or $s.SignatureType -ne 'Authenticode'){ Write-Output ($s.StatusMessage); exit 1 }
            [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($s.SignerCertificate.RawData)).Replace('-','')
            """);
        using var ps = Process.Start(start)!;
        var output = ps.StandardOutput.ReadToEndAsync();
        var error = ps.StandardError.ReadToEndAsync();
        await ps.WaitForExitAsync();
        var err = await error;
        if (ps.ExitCode != 0) throw new InvalidDataException("Windows could not verify the publisher. Setup was blocked. " + err + await output);
        if (!string.Equals((await output).Trim(), expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Unexpected WebYT signing certificate. Setup was blocked.");
    }

    public static bool Running(Product p)
    {
        var processes = Process.GetProcessesByName(p.Id);
        foreach (var process in processes) process.Dispose();
        return processes.Length != 0;
    }

    public static async Task<string> Setup(Product p, Installation? before, string? package, Version? target, bool auto = false, bool repair = false)
    {
        if (Detect(p) != before || before is { Managed: false } && !(repair && before.Code != Guid.Empty))
            throw new IOException("The installation changed or is ambiguous. Check for updates again.");
        if (Running(p)) throw new IOException($"Close {p.Name} and retry.");
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "msiexec.exe")) { UseShellExecute = false };
        start.ArgumentList.Add(repair ? "/fomus" : package == null ? "/x" : "/i");
        start.ArgumentList.Add(package ?? Key(before!.Code));
        start.ArgumentList.Add("/norestart");
        if (auto)
        {
            if (before == null || !before.Managed || target == null || before.Version >= target)
                throw new InvalidOperationException("Automatic update is unavailable.");
            var scope = Info(Key(before.Code), "AssignmentType");
            if (scope != "0" && scope != "1") throw new IOException("Cannot determine installation scope.");
            start.ArgumentList.Add("/passive");
            // The launcher MSI is per-user only. Never pass an empty ALLUSERS=
            // followed by another argument, which MSI can parse as a non-empty value.
            if(p==SelfUpdate.App && scope!="0")
                throw new IOException("This launcher requires a per-user installation.");
            if(scope=="1")start.ArgumentList.Add("ALLUSERS=1");
            else if(p!=SelfUpdate.App){
                start.ArgumentList.Add("ALLUSERS=2");
                start.ArgumentList.Add("MSIINSTALLPERUSER=1");
            }
            Directory.CreateDirectory(Settings.Root);
            start.ArgumentList.Add("/L*V");
            start.ArgumentList.Add(Path.Combine(Settings.Root,p.Id+"-update.log"));
        }
        using var installer = Process.Start(start)!;
        await installer.WaitForExitAsync();
        if (installer.ExitCode == 1602) throw new OperationCanceledException();
        if (installer.ExitCode is not (0 or 3010)) throw new IOException($"Windows Installer returned {installer.ExitCode}."+
            (auto ? $" See {Path.Combine(Settings.Root,p.Id+"-update.log")}." : ""));
        var after = Detect(p);
        if (package == null && !repair ? after != null : after?.Managed != true || after.Version != target)
            throw new IOException("Windows could not confirm the result. Check the installed app.");
        return installer.ExitCode == 3010 ? "Restart Windows to finish" : repair ? "Repaired" : package == null ? "Uninstalled" : "Installed";
    }
}
