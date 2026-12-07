using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using Forms = System.Windows.Forms;

internal sealed class SetupWizard
{
    private readonly Func<string, InstallProfile, Action<int, string>, string> install;
    private readonly string action;
    private bool installing;
    private bool finished;

    internal Window Window { get; private set; }
    internal int ExitCode { get; private set; }

    internal SetupWizard(string directory, InstallProfile profile, bool update,
        Func<string, InstallProfile, Action<int, string>, string> install)
    {
        this.install = install;
        action = update ? "Update" : "Install";
        using (var layout = Resource("SetupWindow.xaml"))
            Window = (Window)XamlReader.Load(layout);
        using (var icon = System.Drawing.Icon.ExtractAssociatedIcon(Forms.Application.ExecutablePath))
        {
            if (icon != null) Window.Icon = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
        }
        var area = SystemParameters.WorkArea;
        Window.MinWidth = Math.Min(Window.MinWidth, area.Width - 16);
        Window.MinHeight = Math.Min(Window.MinHeight, area.Height - 16);
        Window.Width = Math.Min(Window.Width, area.Width - 16);
        Window.Height = Math.Min(Window.Height, area.Height - 16);

        Text("VersionText", "SETUP / " + Setup.ReleaseVersion);
        Text("Heading", update ? "Update your NullGlyph library" : "Choose what to install");
        Text("FooterStatus", update ? "Your choices are carried forward. Favorites and settings stay in place."
            : "Installed for your Windows account.");
        Control<TextBox>("InstallPath").Text = directory;
        Control<TextBox>("ExportPath").Text = profile.Exports;
        BindPack("IconsChoice", profile, InstallProfile.Icons);
        BindPack("SharedChoice", profile, InstallProfile.SharedEmoji);
        BindPack("DiscordChoice", profile, InstallProfile.Discord);
        Control<Button>("PrimaryButton").Content = action + " NullGlyph";
        Control<Button>("PrimaryButton").Click += (sender, args) => Run();
        Control<Button>("SecondaryButton").Click += (sender, args) =>
        {
            if (Control<ScrollViewer>("OptionsPage").Visibility == Visibility.Visible || finished) Window.Close();
            else ShowOptions();
        };
        Control<Button>("CloseButton").Click += (sender, args) => Window.Close();
        Control<Button>("BrowseInstall").Click += (sender, args) => Browse("InstallPath", "Choose the NullGlyph installation folder");
        Control<Button>("BrowseExports").Click += (sender, args) => Browse("ExportPath", "Choose a default folder for saved icons and exports");
        Control<Border>("TitleBar").MouseLeftButtonDown += (sender, args) =>
        {
            if (args.ButtonState == System.Windows.Input.MouseButtonState.Pressed) Window.DragMove();
        };
        Window.Closing += (sender, args) => args.Cancel = installing;
        SetPreview("Rocket", 13, 1.35, 0);
        SetPreview("Ghost", 9, 1.6, .2);
        SetPreview("Party", 11, 1.4, .47);
    }

    private T Control<T>(string name) where T : class { return (T)Window.FindName(name); }
    private void Text(string name, string text) { Control<TextBlock>(name).Text = text; }

    private static Stream Resource(string name)
    {
        return Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
    }

    private void SetPreview(string name, double distance, double seconds, double delay)
    {
        using (var stream = Resource(name + ".png"))
        {
            var bitmap = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            Control<Image>(name + "Image").Source = bitmap;
        }
        if (!SystemParameters.ClientAreaAnimation) return;
        var tile = Control<Border>(name + "Tile");
        var translation = (TranslateTransform)((TransformGroup)tile.RenderTransform).Children[1];
        var bounce = new DoubleAnimation(0, -distance, TimeSpan.FromSeconds(seconds))
        {
            BeginTime = TimeSpan.FromSeconds(delay),
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        translation.BeginAnimation(TranslateTransform.YProperty, bounce);
    }

    private void BindPack(string name, InstallProfile profile, int flag)
    {
        var checkbox = Control<CheckBox>(name);
        checkbox.IsChecked = (profile.Packs & flag) != 0;
        checkbox.Checked += (sender, args) => ShowSelection();
        checkbox.Unchecked += (sender, args) => ShowSelection();
    }

    private int SelectedPacks()
    {
        return (Control<CheckBox>("IconsChoice").IsChecked == true ? InstallProfile.Icons : 0) |
            (Control<CheckBox>("SharedChoice").IsChecked == true ? InstallProfile.SharedEmoji : 0) |
            (Control<CheckBox>("DiscordChoice").IsChecked == true ? InstallProfile.Discord : 0);
    }

    private void ShowSelection()
    {
        int packs = SelectedPacks();
        Control<Button>("PrimaryButton").IsEnabled = packs != 0;
        Text("FooterStatus", packs == 0 ? "Select at least one pack to continue." :
            packs == InstallProfile.All ? "All three packs selected." : "Setup will install the selected packs.");
    }

    private void Browse(string name, string description)
    {
        var field = Control<TextBox>(name);
        using (var dialog = new Forms.FolderBrowserDialog { Description = description, ShowNewFolderButton = true })
        {
            if (Directory.Exists(field.Text)) dialog.SelectedPath = field.Text;
            if (dialog.ShowDialog(new Owner(new WindowInteropHelper(Window).Handle)) == Forms.DialogResult.OK)
                field.Text = dialog.SelectedPath;
        }
    }

    private sealed class Owner : Forms.IWin32Window
    {
        internal Owner(IntPtr handle) { Handle = handle; }
        public IntPtr Handle { get; private set; }
    }

    private void ShowOptions()
    {
        Control<ScrollViewer>("OptionsPage").Visibility = Visibility.Visible;
        Control<Grid>("ProgressPage").Visibility = Visibility.Collapsed;
        Control<Button>("SecondaryButton").Content = "Cancel";
        Control<Button>("PrimaryButton").Content = action + " NullGlyph";
        ShowSelection();
    }

    private void Run()
    {
        if (finished) { Window.Close(); return; }
        string directory = Control<TextBox>("InstallPath").Text;
        var profile = new InstallProfile { Packs = SelectedPacks(), Exports = Control<TextBox>("ExportPath").Text };
        if (profile.Packs == 0) return;
        installing = true;
        Control<Button>("PrimaryButton").IsEnabled = false;
        Control<Button>("SecondaryButton").IsEnabled = false;
        Control<Button>("CloseButton").IsEnabled = false;
        Control<ScrollViewer>("OptionsPage").Visibility = Visibility.Collapsed;
        Control<Grid>("ProgressPage").Visibility = Visibility.Visible;
        Control<StackPanel>("Activity").Children.Clear();
        Text("ProgressHeading", action == "Update" ? "Updating NullGlyph" : "Installing NullGlyph");
        Text("Status", "Copying your selected packs and preparing the app.");
        Text("FooterStatus", "Setup is working…");
        ShowProgress(0, null);

        var worker = new Thread(() =>
        {
            try
            {
                string result = install(directory, profile, (percent, message) =>
                    Window.Dispatcher.BeginInvoke(new Action(() => ShowProgress(percent, message))));
                Window.Dispatcher.BeginInvoke(new Action(() => Finish(result, true)));
            }
            catch (Exception error)
            {
                Window.Dispatcher.BeginInvoke(new Action(() => Finish(error.Message, false)));
            }
        });
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
    }

    private void ShowProgress(int percent, string message)
    {
        Control<ProgressBar>("Progress").Value = percent;
        Text("Percent", percent + "%");
        if (message == null) return;
        Control<StackPanel>("Activity").Children.Add(new TextBlock
        {
            Text = "›  " + message, FontFamily = new FontFamily("Consolas"),
            Foreground = (Brush)Window.FindResource("Accent"), TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(3, 4, 3, 4)
        });
        Control<ScrollViewer>("LogScroll").ScrollToEnd();
    }

    private void Finish(string message, bool success)
    {
        installing = false;
        finished = success;
        ExitCode = success ? 0 : 1;
        Text("ProgressHeading", success ? "NullGlyph is ready" : "Setup is paused");
        Text("Status", message);
        Text("FooterStatus", success ? "Your glyph library is ready to use." : "You can retry or change your setup options.");
        Control<Button>("PrimaryButton").Content = success ? "Finish" : "Retry";
        Control<Button>("PrimaryButton").IsEnabled = true;
        Control<Button>("SecondaryButton").Content = "Back";
        Control<Button>("SecondaryButton").IsEnabled = true;
        Control<Button>("SecondaryButton").Visibility = success ? Visibility.Collapsed : Visibility.Visible;
        Control<Button>("CloseButton").IsEnabled = true;
        Control<Button>("PrimaryButton").Focus();
    }
}
