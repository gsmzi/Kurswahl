using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using GsmKurswahl.Application;
using GsmKurswahl.Storage;

namespace GsmKurswahl.StudentApp;

public sealed class App : Avalonia.Application
{
    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Light;
        var theme = new FluentTheme();
        theme.Palettes[ThemeVariant.Light] = new ColorPaletteResources { Accent = Color.Parse("#1E287D") };
        Styles.Add(theme);
    }
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            try
            {
                var configuredSettings = Environment.GetEnvironmentVariable("GSM_KURSWAHL_SETTINGS");
                var settingsPath = string.IsNullOrWhiteSpace(configuredSettings)
                    ? Path.Combine(AppContext.BaseDirectory, "appsettings.json")
                    : configuredSettings;
                var settings = StudentSettings.Load(settingsPath);
                var arguments = desktop.Args ?? [];
                var testVersion = Array.IndexOf(arguments, "--testversion") >= 0;
                var folderIndex = Array.IndexOf(arguments, "--wahlordner");
                var personalFolder = folderIndex >= 0 && folderIndex + 1 < arguments.Length
                    ? arguments[folderIndex + 1] : Environment.GetEnvironmentVariable("GSM_KURSWAHL_HOME");
                if (string.IsNullOrWhiteSpace(personalFolder))
                    personalFolder = StudentSettings.DeliveredChoiceDirectory(AppContext.BaseDirectory);
                if (!string.IsNullOrWhiteSpace(personalFolder))
                    settings = settings with { HomeDirectory = personalFolder, ChoiceDirectory = "" };
                var catalogPath = settings.ResolveCatalogPath(settingsPath);
                if (testVersion && !File.Exists(catalogPath))
                    catalogPath = Path.Combine(AppContext.BaseDirectory, "samples", "fachangebot-demo.json");
                var catalog = JsonDocuments.ReadCatalog(File.ReadAllBytes(catalogPath));
                var path = settings.ResolveChoicePath();
                var store = new JsonChoiceStore(path, settings.ResolveHomeDirectory());
                StudentSession session;
                if (testVersion)
                    session = new StudentSession(catalog, "demo-testversion", store, allowSelfServicePrerequisites: true);
                else
                {
                    var personal = settings.ReadPersonalProfile(catalog.GraduationYear);
                    session = new StudentSession(catalog, personal.StudentId, store, personal.Profile);
                }
                desktop.MainWindow = new MainWindow(session, path, new OperatingSystemIdentityProvider().GetCurrent().Username);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.Text.Json.JsonException)
            {
                desktop.MainWindow = StartProblemWindow(ex.Message);
            }
        }
        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>Shown when the personal folder cannot be read: what to do first, technical details only on request.</summary>
    public static Window StartProblemWindow(string technicalMessage)
    {
        TextBlock Line(string text, double size = 15, FontWeight weight = FontWeight.Normal) => new() { Text = text, FontSize = size, FontWeight = weight, TextWrapping = TextWrapping.Wrap };
        var panel = new StackPanel { Margin = new Thickness(24), Spacing = 12 };
        panel.Children.Add(Line("Deine Kurswahl konnte nicht geöffnet werden", 20, FontWeight.SemiBold));
        panel.Children.Add(Line("An deiner gespeicherten Wahl wurde nichts verändert."));
        panel.Children.Add(Line($"1. Schließe dieses Fenster.\n2. Öffne in deinem Klassenverzeichnis deinen eigenen Ordner und darin „{GsmKurswahl.Domain.StudentFolderLayout.RootFolder}“.\n3. Starte dort „{Path.GetFileNameWithoutExtension(GsmKurswahl.Domain.StudentFolderLayout.LauncherFile)}“."));
        panel.Children.Add(Line("Klappt es dann immer noch nicht, wende dich an die Oberstufenberatung. Zeige dort am besten die technischen Angaben unten."));
        panel.Children.Add(new Expander { Name = "StartProblemDetails", Header = "Technische Angaben für die Oberstufenberatung", HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
            Content = new SelectableTextBlock { Text = technicalMessage + "\n\nStart mit --wahlordner <Ordner>, GSM_KURSWAHL_HOME oder appsettings.json; Testversion mit --testversion.", TextWrapping = TextWrapping.Wrap, FontSize = 12 } });
        return new Window
        {
            Title = "GSM-Kurswahl", Width = 720, Height = 460, RequestedThemeVariant = ThemeVariant.Light, Background = Brushes.White,
            Foreground = new SolidColorBrush(Color.Parse("#1B2038")), Content = new ScrollViewer { Content = panel }
        };
    }
}
