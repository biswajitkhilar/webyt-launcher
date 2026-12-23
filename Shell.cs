using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using System.Windows.Markup;
using System.Windows.Automation;

namespace WebYT;
partial class Shell : Window
{
    const string Bg = "#0F1117", Sidebar = "#151820", Panel = "#191D26", Line = "#2A303C",
        Bright = "#F3F6FA", Muted = "#A4ADBF", Accent = "#6EE9D0", Dark = "#0F2929", Gold = "#FFC063";
    static SolidColorBrush Paint(string color)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)); b.Freeze(); return b;
    }
    static BitmapImage Bitmap(string file) => new(new Uri("pack://application:,,,/Assets/" + file));
    static Image Logo(string file, double size) => new() { Source = Bitmap(file), Width = size, Height = size };
    static TextBlock T(string text, double size = 14, string color = Bright, bool bold = false) => new()
    {
        Text = text,
        FontSize = size,
        Foreground = Paint(color),
        FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
        VerticalAlignment = VerticalAlignment.Center,
        TextWrapping = TextWrapping.Wrap
    };
    static TextBlock Glyph(string glyph, double size = 17, string color = Muted)
    {
        var t = T(glyph, size, color);
        t.FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        return t;
    }
    static Border Gap(double width = 0, double height = 0) => new() { Width = width, Height = height };
    static StackPanel Stack(params UIElement[] items)
    {
        var s = new StackPanel(); foreach (var item in items) s.Children.Add(item); return s;
    }
    static StackPanel Row(params UIElement[] items)
    {
        var s = Stack(items); s.Orientation = Orientation.Horizontal; s.VerticalAlignment = VerticalAlignment.Center; return s;
    }
    static DockPanel Pair(UIElement left, UIElement right)
    {
        var d = new DockPanel(); DockPanel.SetDock(right, Dock.Right); d.Children.Add(right); d.Children.Add(left); return d;
    }
    static Border Box(UIElement child, string bg = Panel, double pad = 0, double radius = 12, string? stroke = null) => new()
    {
        Child = child,
        Background = Paint(bg),
        Padding = new Thickness(pad),
        CornerRadius = new CornerRadius(radius),
        BorderBrush = Paint(stroke ?? bg),
        BorderThickness = new Thickness(stroke == null ? 0 : 1)
    };
    static readonly ControlTemplate Standard = (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
            xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
          <Border x:Name="box" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}"
              BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="8">
            <Grid>
              <Border x:Name="hover" CornerRadius="8"/>
              <ContentPresenter VerticalAlignment="Center" HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}"
                Margin="{TemplateBinding Padding}"/>
            </Grid>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="hover" Property="Background" Value="#14FFFFFF"/></Trigger>
            <Trigger Property="IsPressed" Value="True"><Setter TargetName="box" Property="Opacity" Value="0.65"/></Trigger>
            <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="box" Property="BorderBrush" Value="#90ECE3"/></Trigger>
            <Trigger Property="IsEnabled" Value="False"><Setter TargetName="box" Property="Opacity" Value="0.55"/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);
    static Button Btn(string name, Action click, string glyph = "", string type = "", bool enabled = true)
    {
        bool primary = type == "primary", bare = type is "bare" or "nav" or "link" or "caption";
        var fg = primary ? Dark : type is "active" or "link" ? Accent : type == "danger" ? "#FFA39C" : type is "nav" or "caption" ? Muted : Bright;
        var row = Row();
        if (glyph != "") row.Children.Add(Glyph(glyph, type is "nav" or "active" ? 18 : type == "caption" ? 12 : 15, fg));
        if (glyph != "" && name != "") row.Children.Add(Gap(type is "nav" or "active" ? 15 : 9));
        if (name != "") row.Children.Add(T(name, type is "nav" or "active" ? 14 : 13, fg, true));
        var b = new Button
        {
            Content = row,
            Template = Standard,
            Cursor = Cursors.Hand,
            IsEnabled = enabled,
            HorizontalContentAlignment = type is "nav" or "active" ? HorizontalAlignment.Left : HorizontalAlignment.Center,
            Padding = new Thickness(name == "" ? 9 : 14, 0, name == "" ? 9 : 14, 0),
            Height = type is "nav" or "active" ? 44 : 37,
            Background = Paint(primary ? Accent : type == "active" ? "#203737" : bare ? "Transparent" : "#242A36"),
            BorderBrush = Paint(primary || bare || type == "active" ? "Transparent" : "#343B4B"),
            BorderThickness = new Thickness(1)
        };
        AutomationProperties.SetName(b, name);
        b.Click += (_, _) => click();
        return b;
    }
    static Button Symbol(string label, string glyph, Action click, string type = "bare")
    {
        var btn = Btn("", click, glyph, type);
        btn.ToolTip = label; AutomationProperties.SetName(btn, label);
        return btn;
    }

    readonly Product[] catalog = Product.Catalog();
    readonly Settings settings = Settings.Load();
    readonly StackPanel nav = Stack(), body = Stack();
    readonly ScrollViewer scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    readonly TextBox search = new()
    {
        Foreground = Paint(Bright),
        CaretBrush = Paint(Accent),
        FontSize = 14,
        VerticalContentAlignment = VerticalAlignment.Center,
        Background = Brushes.Transparent,
        BorderThickness = new Thickness(0)
    };
    readonly TextBlock hint = T("Search apps", 14, Muted);
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromHours(4) };
    string page = "Home", category = "All";
    Product? detail;
    bool checking;
    DateTime? lastCheck;
    readonly bool preview;
    public Shell(bool preview = false)
    {
        this.preview = preview;
        Title = "WebYT Launcher";
        Width = Math.Min(1180, SystemParameters.WorkArea.Width * .94);
        Height = Math.Min(790, SystemParameters.WorkArea.Height * .94);
        MinWidth = 900; MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Icon = Bitmap("WebYT.png");
        FontFamily = new FontFamily("Segoe UI");
        Background = Paint(Bg);
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 65,
            ResizeBorderThickness = new Thickness(6),
            GlassFrameThickness = new Thickness(0),
            UseAeroCaptionButtons = false,
            CornerRadius = new CornerRadius(0)
        });
        var root = new Grid { Background = Paint(Bg) };
        root.ColumnDefinitions.Add(new() { Width = new GridLength(216) });
        root.ColumnDefinitions.Add(new());
        Content = root;
        var side = new DockPanel();
        var brand = Row(Logo("WebYT.png", 33), Gap(11), T("WebYT", 19, Bright, true), Gap(5), T("Launcher", 16, Muted));
        brand.Margin = new Thickness(20, 20, 0, 36);
        DockPanel.SetDock(brand, Dock.Top); side.Children.Add(brand);
        var version = Row(Gap(12), T("WebYT Launcher   " + SelfUpdate.Current, 12, Muted));
        var bottom = Stack(Btn("Preferences", () => Go("Preferences"), "\uE713", "nav"), Gap(0, 13), version);
        bottom.Margin = new Thickness(13, 0, 13, 24); DockPanel.SetDock(bottom, Dock.Bottom); side.Children.Add(bottom);
        nav.Margin = new Thickness(13, 0, 13, 0);
        side.Children.Add(nav);
        var rail = Box(side, Sidebar, 0, 0, Line); rail.BorderThickness = new Thickness(0, 0, 1, 0); root.Children.Add(rail);

        var main = new DockPanel();
        Grid.SetColumn(main, 1); root.Children.Add(main);
        var bar = new Grid { Height = 69 };
        var searchInner = new Grid { Children = { hint, search } };
        hint.IsHitTestVisible = false; hint.Margin = new Thickness(3, 0, 0, 0);
        var lens = Glyph("\uE721", 16); lens.Margin = new Thickness(0, 0, 10, 0);
        var clear = Symbol("Clear search", "\uE711", () => search.Clear()); clear.Visibility = Visibility.Collapsed;
        var wrap = new DockPanel { Children = { lens, clear, searchInner } };
        DockPanel.SetDock(clear, Dock.Right);
        var input = Box(wrap, Sidebar, 0, 9, Line);
        input.Height = 37; input.Padding = new Thickness(13, 0, 3, 0); input.Width = 320;
        input.HorizontalAlignment = HorizontalAlignment.Left; input.Margin = new Thickness(32, 0, 0, 0);
        WindowChrome.SetIsHitTestVisibleInChrome(input, true); bar.Children.Add(input);
        AutomationProperties.SetName(search, "Search WebYT apps");
        search.TextChanged += (_, _) =>
        {
            hint.Visibility = search.Text == "" ? Visibility.Visible : Visibility.Collapsed;
            clear.Visibility = search.Text == "" ? Visibility.Collapsed : Visibility.Visible;
            category = "All"; Go("All apps", null, false);
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && search.Text != "") search.Clear();
            if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { search.Focus(); search.SelectAll(); }
        };
        var maximize = Symbol("Maximize or restore", "\uE922", () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized, "caption");
        var controls = Row(Symbol("Downloads", "\uE896", () => Go("Downloads")), Gap(13),
            new Border { Width = 1, Height = 21, Background = Paint(Line) }, Gap(13),
            Symbol("Minimize", "\uE921", () => WindowState = WindowState.Minimized, "caption"), Gap(6), maximize, Gap(6),
            Symbol("Close", "\uE8BB", Close, "caption"));
        controls.HorizontalAlignment = HorizontalAlignment.Right; controls.Margin = new Thickness(0, 0, 14, 0);
        WindowChrome.SetIsHitTestVisibleInChrome(controls, true); bar.Children.Add(controls);
        var top = Box(bar, Bg, 0, 0, Line); top.BorderThickness = new Thickness(0, 0, 0, 1); DockPanel.SetDock(top, Dock.Top);
        main.Children.Add(top);
        scroll.Content = body; body.Margin = new Thickness(32, 25, 32, 26); main.Children.Add(scroll);
        StateChanged += (_, _) =>
        {
            root.Margin = new Thickness(WindowState == WindowState.Maximized ? 7 : 0);
            maximize.Content = Glyph(WindowState == WindowState.Maximized ? "\uE923" : "\uE922", 12, Muted);
        };
        foreach (var p in catalog.Append(SelfUpdate.App)) p.Local = Windows.Detect(p);
        Activated += (_, _) =>
        {
            if (preview || busy) return;
            bool dirty = false;
            foreach (var p in catalog)
            {
                var installed = Windows.Detect(p);
                if (installed != p.Local) { dirty = true; p.Local = installed; }
            }
            if (dirty) Render();
        };
        Render();
        InitBackground();
        Closing += (_, e) =>
        {
            if (!quitting && tray != null && settings.Background)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            if (tasks.Any(t => t.Active))
            {
                e.Cancel = true;
                MessageBox.Show(this, "Finish setup or cancel your downloads before closing the launcher.", Title);
                Go("Downloads");
            }
        };
    }
    void Go(string to, Product? item = null, bool clear = true)
    {
        if (clear && search.Text != "") search.Clear();
        if (clear) category = "All";
        page = to; detail = item; scroll.ScrollToTop(); Render();
    }

    public async Task Refresh(bool scheduled = false, Product? only = null)
    {
        if (checking) return;
        checking = true; Render();
        async Task Check(Product p)
        {
            try
            {
                p.Local = Windows.Detect(p);
                p.Latest = await Feed.Latest(p);
                p.Error = null;
            }
            catch (Exception e) { p.Error = e.Message; p.Latest = null; }
        }
        await Task.WhenAll(catalog.Append(SelfUpdate.App).Where(p => only == null || only == p).Select(Check));
        lastCheck = DateTime.Now;
        checking = false;
        if (only == null) TrackUpdates();
        Render();
        if (!preview && !quitting && scheduled && settings.AutoUpdate && !tasks.Any(t => t.Active && t.App == SelfUpdate.App))
            foreach (var p in catalog.Where(p => p.CanUpdate && !settings.Excluded.Contains(p.Id) && !Windows.Running(p)))
                Queue(p, true);
    }
}
