using System;
using System.Linq;
using System.ComponentModel;
using System.Diagnostics;
using System.Collections.Specialized;
using Forms = System.Windows.Forms;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;

namespace NullGlyph;

public partial class MainWindow : Window
{
    private const string Origin = "https://nullglyph.local";
    private static readonly string AppData = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NullGlyph");
    private static readonly InstallProfile Profile = InstallProfile.Read(AppContext.BaseDirectory);
    private static string Exports => Profile.Exports;

    private static readonly Lazy<ZipArchive> NotoAssets = new(() => OpenAssetArchive("noto-animated"));
    private static readonly Lazy<ZipArchive> BlobAssets = new(() => OpenAssetArchive("blob-community"));
    private readonly Forms.NotifyIcon tray;
    private readonly OneShotPaste oneShotPaste;
    private readonly ReleaseUpdates? releases = ReleaseUpdates.ForInstalledApp();
    private readonly CancellationTokenSource updateLifetime = new();
    private readonly DispatcherTimer updateBalloon = new() { Interval = TimeSpan.FromSeconds(18) };
    private DateTimeOffset nextUpdateCheck;
    private ReleaseUpdate? availableUpdate;
    private bool browserReady;
    private bool installingUpdate;
    private bool autoPaste;
    private bool exitRequested;
    private bool windowClosed;

    public MainWindow()
    {
        InitializeComponent();
        oneShotPaste = new OneShotPaste(Dispatcher, Reply);
        var area = SystemParameters.WorkArea;
        var inset = 14d;
        Width = Math.Max(MinWidth, Math.Min(Width, area.Width - 2 * inset));
        Height = Math.Max(MinHeight, Math.Min(Height, area.Height - 2 * inset));
        Left = Math.Max(area.Left, area.Right - Width - inset);
        Top = Math.Max(area.Top, area.Bottom - Height - inset);
        tray = new Forms.NotifyIcon
        {
            Text = "NullGlyph — click to restore",
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? System.Drawing.SystemIcons.Application
        };
        Icon = Imaging.CreateBitmapSourceFromHIcon(tray.Icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        tray.MouseUp += (_, args) => Dispatcher.Invoke(() =>
        {
            if (args.Button == Forms.MouseButtons.Right)
                ((ContextMenu)FindResource("TrayActions")).IsOpen = true;
            else if (args.Button == Forms.MouseButtons.Left)
                RestoreFromTray();
        });
        tray.BalloonTipClicked += (_, _) => Dispatcher.Invoke(() =>
        {
            RestoreFromTray();
            ShowUpdate(focus: true);
            HideUpdateBalloon();
        });
        tray.BalloonTipClosed += (_, _) => Dispatcher.Invoke(HideUpdateBalloon);
        updateBalloon.Tick += (_, _) => HideUpdateBalloon();
        Closing += (_, args) =>
        {
            if (exitRequested) return;
            args.Cancel = true;
            SendToTray();
        };
        Application.Current.SessionEnding += (_, _) => exitRequested = true;
        StateChanged += (_, _) => { if (WindowState == WindowState.Minimized) SendToTray(); };
        Closed += (_, _) =>
        {
            windowClosed = true;
            updateLifetime.Cancel();
            updateLifetime.Dispose();
            updateBalloon.Stop();
            oneShotPaste.Dispose();
            tray.Dispose();
            Browser.Dispose();
        };
        Loaded += InitializeBrowser;
    }

    private async void InitializeBrowser(object sender, RoutedEventArgs e)
    {
        Loaded -= InitializeBrowser;
        Browser.Visibility = Visibility.Hidden;
        try
        {
            var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: Path.Combine(AppData, "Browser"));
            await Browser.EnsureCoreWebView2Async(environment);
            var web = Browser.CoreWebView2;
            web.Settings.AreDefaultContextMenusEnabled = false;
            web.Settings.AreDefaultScriptDialogsEnabled = false;
            web.Settings.AreDevToolsEnabled = false;
            web.Settings.IsStatusBarEnabled = false;
            web.Settings.IsZoomControlEnabled = false;
            web.NavigationStarting += (_, args) => args.Cancel = !IsLocal(args.Uri);
            web.NewWindowRequested += (_, args) => args.Handled = true;
            web.AddWebResourceRequestedFilter(Origin + "/*", CoreWebView2WebResourceContext.All,
                CoreWebView2WebResourceRequestSourceKinds.All);
            web.WebResourceRequested += (_, args) => ServeResource(environment, args);
            web.WebMessageReceived += ReceiveMessage;
            web.Navigate(Origin + "/");
        }
        catch (Exception error)
        {
            StartupText.Text = "NullGlyph could not start its interface. " + error.Message;
        }
    }

    private static bool IsLocal(string address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Scheme == "https" && uri.Host == "nullglyph.local" && uri.IsDefaultPort;

    private static void ServeResource(CoreWebView2Environment environment, CoreWebView2WebResourceRequestedEventArgs args)
    {
        var path = new Uri(args.Request.Uri).AbsolutePath.Trim('/');
        if (path.Length == 0) path = "index.html";
        var stream = ReadEmbedded(path);
        var type = Path.GetExtension(path) switch
        {
            ".html" => "text/html; charset=utf-8",
            ".css" => "text/css; charset=utf-8",
            ".js" => "text/javascript; charset=utf-8",
            ".json" => "application/json; charset=utf-8",
            ".gif" => "image/gif",
            ".webp" => "image/webp",
            ".png" => "image/png",
            ".svg" => "image/svg+xml",
            ".gz" => "application/gzip",
            ".txt" => "text/plain; charset=utf-8",
            _ => "application/octet-stream"
        };
        string headers = "Content-Type: " + type + "\r\nX-Content-Type-Options: nosniff";
        args.Response = stream is null
            ? environment.CreateWebResourceResponse(null, 404, "Not Found", headers)
            : environment.CreateWebResourceResponse(stream, 200, "OK", headers);
    }

    private static ZipArchive OpenAssetArchive(string pack) =>
        new(ReadEmbedded($"packs/{pack}.zip") ?? throw new FileNotFoundException("An artwork pack is missing."), ZipArchiveMode.Read);

    private static Stream? ReadEmbedded(string path)
    {
        if (path == "install-options.json")
            return new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(new { packs = Profile.Packs, exports = Exports }));
        if (path.StartsWith("packs/", StringComparison.Ordinal))
        {
            string name = path["packs/".Length..];
            if (!InstallProfile.HasPack(name, Profile.Packs)) return null;
            string file = Path.Combine(AppContext.BaseDirectory, "packs", name);
            if (File.Exists(file)) return File.OpenRead(file);
        }
        if (path.StartsWith("animated/", StringComparison.Ordinal))
        {
            var filename = path["animated/".Length..];
            return filename.StartsWith("blob-", StringComparison.Ordinal)
                ? ReadAsset(BlobAssets.Value, filename["blob-".Length..])
                : ReadAsset(NotoAssets.Value, filename);
        }
        if (path.StartsWith("blob-stickers/", StringComparison.Ordinal))
            return ReadAsset(BlobAssets.Value, path["blob-stickers/".Length..]);
        return ReadManifest(path);
    }

    private static Stream? ReadAsset(ZipArchive archive, string name)
    {
        var entry = archive.GetEntry(name);
        if (entry is null || entry.Length > 2_000_000) return null;
        using var input = entry.Open();
        var result = new MemoryStream((int)entry.Length);
        input.CopyTo(result);
        result.Position = 0;
        return result;
    }

    private static Stream? ReadManifest(string path)
    {
        var assembly = Assembly.GetExecutingAssembly();
        return assembly.GetManifestResourceStream("app/" + path) ??
               assembly.GetManifestResourceStream("app/" + path.Replace('/', '\\'));
    }

    private void ReceiveMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (!IsLocal(e.Source)) return;
        try
        {
            using var json = JsonDocument.Parse(e.WebMessageAsJson);
            var data = json.RootElement;
            var action = data.GetProperty("action").GetString();
            switch (action)
            {
                case "ready":
                    StartupBackdrop.Visibility = Visibility.Collapsed;
                    Startup.Visibility = Visibility.Collapsed;
                    Browser.Visibility = Visibility.Visible;
                    browserReady = true;
                    ShowUpdate();
                    if (releases is not null) _ = Task.Run(ReleaseUpdates.RemoveOldDownloads);
                    _ = CheckForUpdateAsync();
                    break;
                case "installUpdate":
                    _ = InstallUpdateAsync();
                    break;
                case "minimize":
                    SendToTray();
                    break;
                case "close":
                    Close();
                    break;
                case "dragWindow":
                    if (WindowState == WindowState.Normal)
                    {
                        ReleaseCapture();
                        SendMessage(new WindowInteropHelper(this).Handle, 0x00A1, 2, 0);
                    }
                    break;
                case "resize":
                    ReleaseCapture();
                    SendMessage(new WindowInteropHelper(this).Handle, 0x0112, 0xF008, 0);
                    break;
                case "setAutoPaste":
                    autoPaste = IsTrue(data, "enabled");
                    if (!autoPaste) oneShotPaste.Cancel();
                    break;
                case "cancelAutoPaste":
                    oneShotPaste.Cancel();
                    break;
                case "copy":
                    oneShotPaste.Cancel();
                    var isEmoji = IsTrue(data, "emoji");
                    var text = ReadBounded(data, "text", 500_000);
                    if (!isEmoji)
                        text = AssetFiles.SvgWithCredits(text, ReadBounded(data, "credit", 60_000));
                    if (!TryWriteClipboard(() => Clipboard.SetText(text, TextDataFormat.UnicodeText))) break;
                    ReplyCopy(data, isEmoji ? "Unicode emoji" : "SVG",
                        isEmoji ? ClipboardMessage(data, "Emoji copied") : "SVG copied to clipboard", canAutoPaste: true);
                    break;
                case "copyImage":
                    oneShotPaste.Cancel();
                    if (!CopyImage(data)) break;
                    ReplyCopy(data, "PNG image", ClipboardMessage(data, "PNG copied as an image"));
                    break;
                case "copyText":
                    oneShotPaste.Cancel();
                    var copyText = ReadBounded(data, "text", 1500);
                    if (!TryWriteClipboard(() => Clipboard.SetText(copyText, TextDataFormat.UnicodeText))) break;
                    Reply(data.GetProperty("kind").GetString() == "credit" ? "Credit copied." : "GIF link copied.");
                    break;
                case "copyGif":
                    oneShotPaste.Cancel();
                    if (!CopyGif(data)) break;
                    ReplyCopy(data, "Animated GIF", "GIF file copied. Paste it as an attachment in Discord.");
                    break;
                case "export":
                    ReadBounded(data, "request", 64);
                    _ = HandleIconExportAsync(data.Clone());
                    break;
                case "openExports":
                    Open(ResolveExportFolder(ReadOptional(data, "folder", 1024)));
                    break;
                case "upstream":
                    var address = ReadBounded(data, "url", 500);
                    if (Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Scheme == "https" &&
                        uri.IsDefaultPort && uri.Host is "lucide.dev" or "tabler.io" or "phosphoricons.com" or "simpleicons.org" or "openmoji.org" or "github.com" or "googlefonts.github.io" or "blobs.gg" or "www.streamlinehq.com")
                    {
                        if (uri.Host == "github.com" && uri.AbsolutePath is not ("/jdecked/twemoji" or "/microsoft/fluentui-emoji"))
                            break;
                        if (uri.Host == "googlefonts.github.io" && uri.AbsolutePath != "/noto-emoji-animation/")
                            break;
                        Open(uri.AbsoluteUri);
                    }
                    break;
            }
        }
        catch (Exception error)
        {
            Reply(error.Message);
        }
    }

    private static bool IsTrue(JsonElement data, string name) =>
        data.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    private void ReplyCopy(JsonElement data, string format, string message, bool canAutoPaste = false)
    {
        var quick = IsTrue(data, "quick");
        var armed = quick && canAutoPaste && autoPaste &&
            oneShotPaste.Arm(new WindowInteropHelper(this).Handle);
        Browser.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new { message, quick, format, armed }));
    }

    private static string ClipboardMessage(JsonElement data, string message)
    {
        var platform = data.TryGetProperty("platform", out var value) ? value.GetString() : null;
        return platform is "Discord" or "Messenger" or "WhatsApp"
            ? $"{message}. Paste into {platform}."
            : message + ".";
    }

    private bool TryWriteClipboard(Action write)
    {
        const int clipboardBusy = unchecked((int)0x800401D0);
        Dispatcher.VerifyAccess();
        try
        {
            write();
            return true;
        }
        catch (ExternalException error) when (error.HResult == clipboardBusy)
        {
            Reply("The clipboard is busy. Try copying again.");
        }
        catch (ExternalException)
        {
            Reply("Windows could not write to the clipboard. Try copying again.");
        }
        return false;
    }

    private bool CopyImage(JsonElement data)
    {
        var bytes = Convert.FromBase64String(ReadBounded(data, "content", 2_500_000));
        using var buffer = new MemoryStream(bytes, writable: false);
        var decoder = new PngBitmapDecoder(buffer, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var frame = decoder.Frames[0];
        var clipboard = new DataObject();
        clipboard.SetImage(frame);
        using var png = new MemoryStream(bytes, writable: false);
        clipboard.SetData("PNG", png, false);
        return TryWriteClipboard(() => Clipboard.SetDataObject(clipboard, true));
    }

    private static byte[] GetGif(JsonElement data, out string id)
    {
        id = ReadBounded(data, "id", 48);
        if (id.Length == 0 || id.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-')))
            throw new InvalidDataException("The animated sticker name is invalid.");
        using var embedded = ReadEmbedded($"animated/{id}.gif") ??
            throw new FileNotFoundException("The animated sticker could not be read.");
        using var buffer = new MemoryStream();
        embedded.CopyTo(buffer);
        return buffer.ToArray();
    }

    private bool CopyGif(JsonElement data)
    {
        var bytes = GetGif(data, out string id);
        // A file drop preserves animation when receiving apps accept pasted attachments.
        var folder = Path.Combine(AppData, "Copied GIFs");
        Directory.CreateDirectory(folder);
        var filename = id.StartsWith("blob-", StringComparison.Ordinal) ? id : $"noto-{id}";
        var path = Path.Combine(folder, filename + ".gif");
        if (!File.Exists(path) || !bytes.SequenceEqual(File.ReadAllBytes(path)))
            File.WriteAllBytes(path, bytes);
        return TryWriteClipboard(() => Clipboard.SetFileDropList(new StringCollection { path }));
    }

    private static string ExportName(JsonElement data, string field)
    {
        var name = ReadBounded(data, field, 160).Trim();
        if (name.Length == 0 || !char.IsAsciiLetterOrDigit(name[0]) ||
            name.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or ' ')))
            throw new InvalidDataException("Enter a filename using letters, numbers, spaces, dashes, or underscores.");
        return name;
    }

    private static string ResolveExportFolder(string folder)
    {
        folder = folder.Trim().Trim('"').Trim();
        if (folder.Length == 0)
        {
            Directory.CreateDirectory(Exports);
            return Exports;
        }
        if (!Path.IsPathFullyQualified(folder))
            throw new InvalidDataException("Enter the full path to an existing folder.");
        var fullPath = Path.GetFullPath(folder);
        if (!Directory.Exists(fullPath))
            throw new DirectoryNotFoundException("That folder could not be opened. Check the destination path.");
        return fullPath;
    }

    private async Task HandleIconExportAsync(JsonElement data)
    {
        var request = ReadBounded(data, "request", 64);
        try
        {
            var asset = ExportName(data, "asset");
            var name = ExportName(data, "name");
            var format = ReadBounded(data, "format", 3);
            var specified = ReadOptional(data, "folder", 1024).Trim().Trim('"').Trim();
            // Keep reads from the shared animation archive on the same thread as WebView image requests.
            var gif = format == "gif" ? GetGif(data, out _) : null;
            var (root, path) = await Task.Run(() =>
            {
                var credit = ReadBounded(data, "credit", 60_000);
                byte[] bytes = format switch
                {
                    "svg" => Encoding.UTF8.GetBytes(AssetFiles.SvgWithCredits(ReadBounded(data, "content", 500_000), credit)),
                    "png" => AssetFiles.PngWithCredits(Convert.FromBase64String(ReadBounded(data, "content", 24_000_000)), credit),
                    "ico" => AssetFiles.IcoWithCredits(Convert.FromBase64String(ReadBounded(data, "content", 1_000_000)), credit),
                    "txt" => Encoding.UTF8.GetBytes(ReadBounded(data, "content", 1024)),
                    "gif" => gif!,
                    _ => throw new InvalidDataException("Choose SVG, PNG, ICO, TXT, or GIF.")
                };
                var destination = ResolveExportFolder(specified);
                var downloaded = AssetFiles.WriteDownload(destination, asset, format, name, bytes,
                    format == "gif" ? Encoding.UTF8.GetBytes(credit) : null);
                return (destination, downloaded);
            });
            if (windowClosed) return;
            Browser.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new
            {
                type = "iconExport", request, ok = true, root = specified.Length == 0 ? "" : root,
                folder = Path.GetDirectoryName(path), name = Path.GetFileName(path), message = $"Downloaded {Path.GetFileName(path)}"
            }));
        }
        catch (Exception error)
        {
            if (windowClosed) return;
            Browser.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new
            {
                type = "iconExport", request, ok = false, message = error.Message
            }));
        }
    }

    private static string ReadOptional(JsonElement data, string property, int limit) =>
        data.TryGetProperty(property, out _) ? ReadBounded(data, property, limit) : "";

    private static string ReadBounded(JsonElement data, string property, int limit)
    {
        var value = data.GetProperty(property).GetString() ?? "";
        if (value.Length > limit) throw new InvalidDataException("The selected icon is too large.");
        return value;
    }

    private void SendToTray()
    {
        oneShotPaste.Cancel();
        if (IsVisible) Hide();
        // WPF can leave the HWND iconic after Hide, which confuses a pinned relaunch.
        WindowState = WindowState.Normal;
        tray.Visible = true;
    }

    internal void RestoreFromTray()
    {
        if (exitRequested || windowClosed || Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
        ((ContextMenu)FindResource("TrayActions")).IsOpen = false;
        if (!IsVisible) Show();
        WindowState = WindowState.Normal;
        var handle = new WindowInteropHelper(this).Handle;
        ShowWindow(handle, 9); // SW_RESTORE clears the native minimized state.
        Activate();
        SetForegroundWindow(handle);
        if (!updateBalloon.IsEnabled) tray.Visible = false;
        _ = CheckForUpdateAsync();
    }

    private async Task CheckForUpdateAsync()
    {
        if (releases is null || !browserReady || windowClosed || DateTimeOffset.UtcNow < nextUpdateCheck) return;
        nextUpdateCheck = DateTimeOffset.UtcNow.AddHours(1);
        try
        {
            var update = await releases.FindAsync(updateLifetime.Token);
            if (windowClosed || update is null || update.Version == availableUpdate?.Version) return;
            availableUpdate = update;
            ShowUpdate();
            string notification = Path.Combine(AppData, "update-notified.txt");
            if (File.Exists(notification) && string.Equals(File.ReadAllText(notification), update.Version.ToString(), StringComparison.Ordinal))
                return;
            tray.Visible = true;
            updateBalloon.Start();
            tray.ShowBalloonTip(12_000, "NullGlyph update available",
                $"NullGlyph {update.Version} is ready to install. Open NullGlyph to update.", Forms.ToolTipIcon.Info);
            Directory.CreateDirectory(AppData);
            File.WriteAllText(notification, update.Version.ToString());
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or JsonException
            or InvalidDataException or IOException or UnauthorizedAccessException)
        {
            // Being offline or unable to save notification history must not interrupt the picker.
        }
    }

    private void HideUpdateBalloon()
    {
        updateBalloon.Stop();
        if (!windowClosed && IsVisible) tray.Visible = false;
    }

    private async Task InstallUpdateAsync()
    {
        if (releases is null || availableUpdate is null || installingUpdate || windowClosed) return;
        installingUpdate = true;
        ShowUpdate("Downloading and verifying the installer…");
        var cancellation = updateLifetime.Token;
        string? installer = null;
        try
        {
            installer = await releases.DownloadAsync(availableUpdate, cancellation);
            cancellation.ThrowIfCancellationRequested();
            using var setup = Process.Start(new ProcessStartInfo(installer) { UseShellExecute = true }) ??
                throw new InvalidOperationException("Windows couldn't open the update installer.");
            ShowUpdate("Installer opened.");
            await setup.WaitForExitAsync(cancellation);
            installingUpdate = false;
            ShowUpdate();
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or InvalidDataException or IOException or
            UnauthorizedAccessException or Win32Exception or InvalidOperationException)
        {
            installingUpdate = false;
            if (!windowClosed) ShowUpdate(error is InvalidDataException ? error.Message : "The update couldn't be installed. Try again.");
        }
        finally
        {
            if (installer is not null) ReleaseUpdates.TryRemoveDownload(installer);
        }
    }

    private void ShowUpdate(string? status = null, bool focus = false)
    {
        if (!browserReady || windowClosed || availableUpdate is null) return;
        Browser.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new
        {
            type = "update", version = availableUpdate.Version.ToString(), status, busy = installingUpdate, focus
        }));
    }

    private void OpenFromTray(object sender, RoutedEventArgs e) => RestoreFromTray();

    private void ExitFromTray(object sender, RoutedEventArgs e)
    {
        exitRequested = true;
        ((ContextMenu)FindResource("TrayActions")).IsOpen = false;
        Close();
    }

    [DllImport("user32.dll")] private static extern bool ShowWindow(nint handle, int command);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint handle);

    private static void Open(string target) => Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
    private void Reply(string message) => Browser.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new { message }));
    private void CloseStartup(object sender, MouseButtonEventArgs e) => Close();

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern nint SendMessage(nint handle, uint message, nint wParam, nint lParam);
}
