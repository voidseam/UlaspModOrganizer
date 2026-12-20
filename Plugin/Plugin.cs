using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using UlaspModOrganizer.Library;
using UlaspModOrganizer.Sorting;
using UlaspModOrganizer.Windows;

namespace UlaspModOrganizer;

// Punto de entrada: Dalamud crea esta clase al cargar el plugin y llama a Dispose al descargarlo.
public sealed class Plugin : IDalamudPlugin
{
    private static readonly string[] CommandNames = ["/umo", "/modorganizer"];
    private static readonly TimeSpan MoveBudget = TimeSpan.FromMilliseconds(4);

    [PluginService] private static IDalamudPluginInterface PluginInterface { get; set; } = null!;
    [PluginService] private static ICommandManager Commands { get; set; } = null!;
    [PluginService] private static IFramework Framework { get; set; } = null!;
    [PluginService] private static IDataManager Data { get; set; } = null!;
    [PluginService] private static IPluginLog Log { get; set; } = null!;

    private readonly WindowSystem windows = new("UlaspModOrganizer");
    private readonly MainWindow mainWindow;
    private readonly SettingsWindow settingsWindow;
    private readonly Mover mover;
    private readonly string[] commands;

    public Plugin()
    {
        var config = PluginInterface.GetPluginConfig() as Configuration
            ?? new Configuration { ThemeName = SharedTheme.Find(PluginInterface.ConfigFile.DirectoryName) };
        config.Migrate();
        config.Rules ??= []; // la primera vez no hay reglas
        config.ActivePreset = ActivePreset.Find(config.ActivePreset, config.Rules, config.RulePresets);
        config.Rules = ActivePreset.BuiltInRules(config.ActivePreset) ?? config.Rules; // el de ejemplo puede haber mejorado con una actualización
        void Save() => PluginInterface.SavePluginConfig(config);
        Theme.Current = ThemePresets.Get(config.ThemeName);

        var library = new PenumbraLibrary(PluginInterface, new GameActions(Data));
        mover = new Mover(library, undo =>
        {
            config.Undo = undo;
            Save();
        }, () => DateTime.UtcNow);

        settingsWindow = new SettingsWindow(config, Save, () => mainWindow!.RulesWereChanged());
        mainWindow = new MainWindow(library, mover, config, Save, Log, settingsWindow.Toggle);
        windows.AddWindow(mainWindow);
        windows.AddWindow(settingsWindow);

        Framework.Update += OnUpdate;
        PluginInterface.UiBuilder.Draw += windows.Draw;
        PluginInterface.UiBuilder.OpenMainUi += mainWindow.Toggle;
        PluginInterface.UiBuilder.OpenConfigUi += settingsWindow.Toggle;
        // Si otro plugin ya usa uno, se queda con él: solo se quitan los que se pudieron añadir.
        commands = CommandNames.Where(name => Commands.AddHandler(name,
            new CommandInfo((_, _) => mainWindow.Toggle()) { HelpMessage = "Open UMO - Ulasp's Mod Organizer." })).ToArray();
    }

    private void OnUpdate(IFramework framework) => mover.Step(MoveBudget);

    public void Dispose()
    {
        foreach (var name in commands) Commands.RemoveHandler(name);
        PluginInterface.UiBuilder.OpenConfigUi -= settingsWindow.Toggle;
        PluginInterface.UiBuilder.OpenMainUi -= mainWindow.Toggle;
        PluginInterface.UiBuilder.Draw -= windows.Draw;
        Framework.Update -= OnUpdate;
        windows.RemoveAllWindows();
    }
}
