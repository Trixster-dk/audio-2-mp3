using System.Windows;

namespace Audio2MP3;

public partial class App : Application
{
    public static AppSettings Settings { get; private set; } = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, args) =>
        {
            AppLog.Write(args.Exception.ToString(), true);
            MessageBox.Show(args.Exception.Message + "\n\n" + AppLog.FilePath, "Audio2MP3", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };
        Settings = AppSettings.Load();
        Loc.Instance.SetLanguage(Settings.Language);
        ApplyTheme(Settings.Theme);
        AppLog.RotateIfLarge();

        var window = new MainWindow();
        MainWindow = window;
        window.Show();
        if (e.Args.Length > 0) _ = window.AddPathsAsync(e.Args);
    }

    public static void ApplyTheme(string theme)
    {
        var name = theme == "light" ? "Light" : "Dark";
        var dictionaries = Current.Resources.MergedDictionaries;
        dictionaries[0] = new ResourceDictionary { Source = new Uri($"Themes/{name}.xaml", UriKind.Relative) };
    }
}
