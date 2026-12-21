using System;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using TexFrenzy.Engine;
using TexFrenzy.Penumbra;
using TexFrenzy.Windows;

namespace TexFrenzy;

public sealed class Plugin : IDalamudPlugin
{
    public string Name => "TexFrenzy";

    [PluginService] public static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] public static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] public static IDataManager DataManager { get; private set; } = null!;
    [PluginService] public static ITextureProvider TextureProvider { get; private set; } = null!;
    [PluginService] public static IFramework Framework { get; private set; } = null!;
    [PluginService] public static IObjectTable ObjectTable { get; private set; } = null!;
    [PluginService] public static IPluginLog Log { get; private set; } = null!;

    public static Configuration Config { get; private set; } = null!;
    public static string CurrentVersion => typeof(Plugin).Assembly.GetName().Version?.ToString() ?? "1.1.0.0";

    private readonly WindowSystem _windowSystem = new("TexFrenzy");
    private readonly ProjectManager _project;
    private readonly PenumbraBridge _penumbra;
    private readonly ChangelogWindow _changelogWindow;
    private readonly MainWindow _mainWindow;

    public Plugin()
    {
        Config = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();

        _project = new ProjectManager();
        WorkspacePersistence.LoadSession(_project);
        _penumbra = new PenumbraBridge();
        _changelogWindow = new ChangelogWindow();
        _mainWindow = new MainWindow(_project, _penumbra, _changelogWindow);
        _windowSystem.AddWindow(_mainWindow);
        _windowSystem.AddWindow(_changelogWindow);

        CommandManager.AddHandler("/texfrenzy", new CommandInfo(OnCommand)
        {
            HelpMessage = "Open TexFrenzy — In-Game Texture Studio & Mod Merger."
        });
        CommandManager.AddHandler("/tf", new CommandInfo(OnCommand)
        {
            HelpMessage = "Alias for /texfrenzy."
        });

        PluginInterface.UiBuilder.Draw += DrawUi;
        PluginInterface.UiBuilder.OpenMainUi += ToggleMainWindow;
        PluginInterface.UiBuilder.OpenConfigUi += ToggleMainWindow;
    }

    private void DrawUi()
    {
        _windowSystem.Draw();
        _mainWindow.Tutorial.Draw(_mainWindow.IsOpen);
    }

    private void OnCommand(string command, string args)
    {
        ToggleMainWindow();
    }

    private void ToggleMainWindow()
    {
        _penumbra.RefreshAvailability();
        _mainWindow.IsOpen = !_mainWindow.IsOpen;
    }

    public void Dispose()
    {
        PluginInterface.UiBuilder.Draw -= DrawUi;
        PluginInterface.UiBuilder.OpenMainUi -= ToggleMainWindow;
        PluginInterface.UiBuilder.OpenConfigUi -= ToggleMainWindow;

        CommandManager.RemoveHandler("/texfrenzy");
        CommandManager.RemoveHandler("/tf");

        _windowSystem.RemoveAllWindows();
        _mainWindow.Dispose();
        _project.Dispose();
    }
}
