using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CmlLib.Core;
using CmlLib.Core.Auth;
using CmlLib.Core.ProcessBuilder;

namespace WinterClient;

public partial class MainWindow : Window
{
    // Change this to whatever admin code you want.
    const string AdminPass = "admin";

    static readonly string Root = OperatingSystem.IsMacOS()
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support", "wintermc")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ".wintermc");
    static readonly string GameDir = Path.Combine(Root, "game");
    static readonly string ModStore = Path.Combine(Root, "winter-mod");

    readonly MinecraftLauncher launcher = new(new MinecraftPath(GameDir));
    readonly Random rng = new();
    readonly List<TextBlock> flakes = new();
    bool busy;
    MSession? session;

    public MainWindow()
    {
        InitializeComponent();
        RamSlider.ValueChanged += (_, _) => RamText.Text = $"{(int)RamSlider.Value} GB memory";
        launcher.FileProgressChanged += (_, a) => Dispatcher.UIThread.Post(() =>
        {
            if (a.TotalTasks > 0) Bar.Value = 100.0 * a.ProgressedTasks / a.TotalTasks;
            Status("Downloading " + a.Name);
        });
        Loaded += async (_, _) =>
        {
            InitSnow();
            RefreshModText();
            await LoadVersions();
        };
    }

    void Status(string text) => StatusText.Text = text;

    async Task LoadVersions()
    {
        try
        {
            Status("Loading versions...");
            var all = await launcher.GetAllVersionsAsync();
            var names = all
                .Where(v => string.Equals(Convert.ToString(v.Type), "release", StringComparison.OrdinalIgnoreCase))
                .Select(v => v.Name)
                .ToList();
            VersionBox.ItemsSource = names;
            VersionBox.SelectedIndex = 0;
            Status("Ready");
        }
        catch
        {
            Status("Could not load versions. Check your internet.");
        }
    }

    async void Login_Click(object? s, RoutedEventArgs e)
    {
        LoginBtn.IsEnabled = false;
        Status("Opening Microsoft sign-in in your browser...");
        try
        {
            session = await MicrosoftAuth.LoginAsync((code, url) =>
            {
                AccText.Text = "Code: " + code;
                Status($"Go to {url} and enter the code {code}");
                try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
            });
            AccText.Text = session.Username ?? "Signed in";
            LoginBtn.Content = "Switch account";
            Status("Signed in as " + session.Username);
        }
        catch (Exception ex)
        {
            session = null;
            Status("Login failed: " + ex.Message);
        }
        finally
        {
            LoginBtn.IsEnabled = true;
        }
    }

    void PlayBtn_Enter(object? s, PointerEventArgs e) => PlayBtn.Background = new SolidColorBrush(Color.FromRgb(0x7A, 0xC6, 0xFF));
    void PlayBtn_Leave(object? s, PointerEventArgs e) => PlayBtn.Background = new SolidColorBrush(Color.FromRgb(0x4D, 0xB2, 0xFF));

    async void Play_Click(object? s, PointerReleasedEventArgs e)
    {
        if (busy) return;
        if (VersionBox.SelectedItem is not string ver) { Status("Pick a version first."); return; }
        if (session == null) { Status("Sign in with Microsoft first."); return; }

        busy = true;
        PlayText.Text = "LAUNCHING...";
        Bar.Value = 0;
        try
        {
            PrepareMods();
            await launcher.InstallAsync(ver);
            Status("Starting Minecraft...");
            var process = await launcher.BuildProcessAsync(ver, new MLaunchOption
            {
                Session = session,
                MaximumRamMb = (int)RamSlider.Value * 1024
            });
            process.Start();
            Bar.Value = 100;
            Status("Minecraft started!");
        }
        catch (Exception ex)
        {
            Status("Error: " + ex.Message);
        }
        finally
        {
            busy = false;
            PlayText.Text = "PLAY";
        }
    }

    // Clears the game's mods folder, then copies in only the admin's mod.
    void PrepareMods()
    {
        var mods = Path.Combine(GameDir, "mods");
        Directory.CreateDirectory(mods);
        Directory.CreateDirectory(ModStore);
        foreach (var f in Directory.GetFiles(mods, "*.jar")) File.Delete(f);
        foreach (var f in Directory.GetFiles(ModStore, "*.jar"))
            File.Copy(f, Path.Combine(mods, Path.GetFileName(f)), true);
    }

    void RefreshModText()
    {
        Directory.CreateDirectory(ModStore);
        var files = Directory.GetFiles(ModStore, "*.jar");
        ModText.Text = files.Length == 0 ? "No mod set." : "Current mod: " + Path.GetFileName(files[0]);
    }

    void AdminOpen_Click(object? s, PointerReleasedEventArgs e)
    {
        CodeBox.Text = "";
        CodeError.Text = "";
        AdminLogin.IsVisible = true;
        AdminTools.IsVisible = false;
        AdminPanel.IsVisible = true;
    }

    void AdminUnlock_Click(object? s, RoutedEventArgs e)
    {
        if (CodeBox.Text == AdminPass)
        {
            AdminLogin.IsVisible = false;
            AdminTools.IsVisible = true;
            RefreshModText();
        }
        else CodeError.Text = "Wrong code.";
    }

    void AdminClose_Click(object? s, RoutedEventArgs e) => AdminPanel.IsVisible = false;

    async void ChooseMod_Click(object? s, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            AllowMultiple = false,
            FileTypeFilter = new[] { new FilePickerFileType("Minecraft mod") { Patterns = new[] { "*.jar" } } }
        });
        if (files.Count == 0) return;
        var path = files[0].TryGetLocalPath();
        if (path == null) return;
        Directory.CreateDirectory(ModStore);
        foreach (var f in Directory.GetFiles(ModStore, "*.jar")) File.Delete(f);
        File.Copy(path, Path.Combine(ModStore, Path.GetFileName(path)), true);
        RefreshModText();
    }

    void RemoveMod_Click(object? s, RoutedEventArgs e)
    {
        Directory.CreateDirectory(ModStore);
        foreach (var f in Directory.GetFiles(ModStore, "*.jar")) File.Delete(f);
        RefreshModText();
    }

    void InitSnow()
    {
        for (int i = 0; i < 45; i++)
        {
            var t = new TextBlock
            {
                Text = "❄",
                FontSize = rng.Next(8, 20),
                Foreground = new SolidColorBrush(Color.FromArgb((byte)rng.Next(40, 140), 200, 225, 255))
            };
            Canvas.SetLeft(t, rng.Next(0, 700));
            Canvas.SetTop(t, rng.Next(0, 540));
            Snow.Children.Add(t);
            flakes.Add(t);
        }
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        timer.Tick += (_, _) =>
        {
            foreach (var f in flakes)
            {
                var y = Canvas.GetTop(f) + 1 + f.FontSize / 8;
                if (y > 560) { y = -20; Canvas.SetLeft(f, rng.Next(0, 700)); }
                Canvas.SetTop(f, y);
            }
        };
        timer.Start();
    }
}
