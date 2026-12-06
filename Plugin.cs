using Dalamud.Game.Command;
using Dalamud.Game.Gui.Dtr;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using System;
using System.Linq;

namespace PluginCollectionsManager;

public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface Interface { get; private set; } = null!;
    [PluginService] internal static ICommandManager Commands { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;
    [PluginService] internal static IChatGui Chat { get; private set; } = null!;
    [PluginService] internal static ITextureProvider Textures { get; private set; } = null!;
    [PluginService] internal static IDtrBar DtrBar { get; private set; } = null!;

    internal static Configuration Config { get; private set; } = null!;
    internal readonly WindowSystem Windows = new("PluginCollectionsManager");
    internal readonly SwitchQueue Queue;
    internal readonly PluginIconCache Icons = new();
    private readonly MainWindow window;
    private IDtrBarEntry? serverBarEntry;

    public Plugin()
    {
        Config = Interface.GetPluginConfig() as Configuration ?? new Configuration();
        MigrateCollections();
        Queue = new SwitchQueue();
        window = new MainWindow(this);
        Windows.AddWindow(window);
        UpdateServerBar();
        Commands.AddHandler("/plugincollections", new CommandInfo(OnCommand)
        {
            HelpMessage = "Открыть менеджер или: run|on|off|toggle <коллекция>."
        });
        Interface.UiBuilder.Draw += Draw;
        Interface.UiBuilder.OpenConfigUi += Open;
        Interface.UiBuilder.OpenMainUi += Open;
        Interface.ActivePluginsChanged += Queue.OnActivePluginsChanged;
        Framework.Update += Queue.Update;
    }

    internal static void Save() => Interface.SavePluginConfig(Config);

    private static void MigrateCollections()
    {
        var changed = false;
        foreach (var collection in Config.Collections)
        {
            if (collection.PluginNames.Count == 0) continue;
            foreach (var oldName in collection.PluginNames)
            {
                var match = Interface.InstalledPlugins.FirstOrDefault(p => p.InternalName.Equals(oldName, StringComparison.OrdinalIgnoreCase))
                    ?? Interface.InstalledPlugins.FirstOrDefault(p => p.Name.Equals(oldName, StringComparison.OrdinalIgnoreCase));
                var id = match?.InternalName ?? oldName;
                if (!collection.Members.Any(member => member.InternalName.Equals(id, StringComparison.OrdinalIgnoreCase)))
                    collection.Members.Add(new CollectionPlugin { InternalName = id });
            }
            collection.PluginNames.Clear();
            changed = true;
        }
        if (changed) Save();
    }
    private void Draw() => Windows.Draw();
    private void Open() => window.IsOpen = true;

    internal void UpdateServerBar()
    {
        if (!Config.ShowServerBar)
        {
            serverBarEntry?.Remove();
            serverBarEntry = null;
            return;
        }

        serverBarEntry ??= DtrBar.Get("Plugin Collections Manager");
        var text = new SeStringBuilder();
        if (Config.ServerBarDisplay != ServerBarDisplayMode.Text)
            text.AddIcon(BitmapFontIcon.GroupFinder);
        if (Config.ServerBarDisplay == ServerBarDisplayMode.IconAndText)
            text.AddText(" Коллекции");
        else if (Config.ServerBarDisplay == ServerBarDisplayMode.Text)
            text.AddText("Коллекции");
        serverBarEntry.Text = text.Build();
        serverBarEntry.Tooltip = "Открыть менеджер коллекций плагинов";
        serverBarEntry.OnClick = _ => Open();
        serverBarEntry.Shown = true;
    }

    internal static void OpenPluginUi(IExposedPlugin target)
    {
        if (!target.IsLoaded) return;
        try
        {
            if (target.HasMainUi) target.OpenMainUi();
            else if (target.HasConfigUi) target.OpenConfigUi();
        }
        catch (Exception exception)
        {
            Log.Warning(exception, "Could not open UI for {Plugin}", target.InternalName);
            Chat.PrintError($"Не удалось открыть окно плагина «{target.Name}».");
        }
    }

    private void OnCommand(string command, string args)
    {
        var parts = args.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) { Open(); return; }
        if (parts.Length < 2) { Chat.PrintError("Использование: /plugincollections run|on|off|toggle <коллекция>"); return; }
        var collection = Config.Collections.FirstOrDefault(x => x.Name.Equals(parts[1].Trim('"'), StringComparison.OrdinalIgnoreCase));
        if (collection is null) { Chat.PrintError($"Коллекция «{parts[1]}» не найдена."); return; }
        switch (parts[0].ToLowerInvariant())
        {
            case "run": case "on": Queue.StartCollection(collection, true); break;
            case "off": Queue.StartCollection(collection, false); break;
            case "toggle": Queue.StartCollection(collection, !Queue.IsCollectionFullyEnabled(collection)); break;
            default: Chat.PrintError("Доступно: run, on, off, toggle."); break;
        }
    }

    public void Dispose()
    {
        Framework.Update -= Queue.Update;
        Interface.ActivePluginsChanged -= Queue.OnActivePluginsChanged;
        Interface.UiBuilder.Draw -= Draw;
        Interface.UiBuilder.OpenConfigUi -= Open;
        Interface.UiBuilder.OpenMainUi -= Open;
        Commands.RemoveHandler("/plugincollections");
        serverBarEntry?.Remove();
        Save();
        Windows.RemoveAllWindows();
        window.Dispose();
        Icons.Dispose();
    }
}
