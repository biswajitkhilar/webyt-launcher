using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WebYT;
partial class Shell
{
    public async Task Preview(string directory)
    {
        // Exercise the real window and its chrome off screen without opening another app.
        WindowStartupLocation = WindowStartupLocation.Manual;
        ShowInTaskbar = false;
        Left = -30000; Top = -30000;
        Width = 1160; Height = 740;
        Opacity = 0;
        Show();
        await Refresh();
        Directory.CreateDirectory(directory);
        foreach (var view in new[] { "Home", "Installed", "All apps", "Updates", "Preferences", "Downloads", "Details" })
        {
            Go(view == "Details" ? "Home" : view, view == "Details" ? catalog[0] : null);
            Snapshot(Path.Combine(directory, view + ".png"));
        }
#if DEBUG
        var launcher = SelfUpdate.App;
        var next = new Version(SelfUpdate.Current.Major, SelfUpdate.Current.Minor, SelfUpdate.Current.Build + 1);
        var local = new Installation(Guid.NewGuid(), SelfUpdate.Current, Environment.ProcessPath!);
        if (!SelfUpdate.Ready(local,next) || SelfUpdate.Ready(null,next) ||
            SelfUpdate.Ready(local,SelfUpdate.Current) || SelfUpdate.Ready(local,new Version(0,0,1)) ||
            SelfUpdate.Ready(local with {Path="other.exe"},next) || SelfUpdate.Ready(local with {Problem="Duplicate"},next))
            throw new Exception("Invalid launcher update eligibility");
        var originalLocal=launcher.Local;
        var originalRelease=launcher.Latest;
        launcher.Local=local;
        launcher.Latest=new Release(next,2_000_000,new string('0',64),"Release preview",DateTime.Now);
        Go("Updates");
        if (!LauncherUpgrade) throw new Exception("Launcher update missing");
        launcher.Local=originalLocal;
        launcher.Latest=originalRelease;
        var product = catalog[0];
        product.Local = new Installation(Guid.NewGuid(), new Version(0, 1, 0), "");
        product.Latest = new Release(new Version(0, 2, 0), 1024, new string('0', 64), "", DateTime.Now);
        if (!product.CanUpdate) throw new Exception("Upgrade detection failed");
        Go("Updates");
        var transfer = new Job(product, product.Latest, product.Local, false) { State = "Downloading" };
        tasks.Add(transfer);
        transfer.Progress(.25);
        Go("Downloads");
        Render();
        transfer.Pause = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Render();
        transfer.Active = false;
        transfer.Retry = true;
        transfer.Stopped = true;
        transfer.State = "Cancelled";
        Render();
        if (transfer.Meter.Value != .25) throw new Exception("Download progress failed");
        product.Local = product.Local with { Version = new Version(0, 3, 0) };
        if (product.CanUpdate) throw new Exception("Downgrade offered");
        search.Text = "unknown-product";
        search.Clear();
        if (page != "All apps") throw new Exception("Search navigation failed");
        File.WriteAllText(Path.Combine(directory, "checks.txt"), "PASS: launcher update eligibility, app update offered, downgrade suppressed, progress, pause, cancellation and search views.");
#endif
    }
    void Snapshot(string path)
    {
        const int w = 1160, h = 740;
        var root = (FrameworkElement)Content;
        root.Measure(new Size(w, h));
        root.Arrange(new Rect(0, 0, w, h));
        root.UpdateLayout();
        var image = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        image.Render(root);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(image));
        using var file = File.Create(path);
        png.Save(file);
    }
}
