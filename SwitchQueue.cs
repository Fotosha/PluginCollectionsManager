using System.Diagnostics;
using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Plugin.Services;
using Dalamud.Plugin;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.System.String;

namespace PluginCollectionsManager;

/// <summary>Runs one operation at a time and advances only after the plugin manager reports the requested state.</summary>
internal sealed unsafe class SwitchQueue
{
    private readonly Queue<SwitchOperation> operations = new();
    private SwitchOperation? current;
    private readonly Stopwatch clock = new();
    private int attempts;
    public string Status { get; private set; } = "Готов.";
    public string? LastError { get; private set; }
    public bool IsBusy => current is not null || operations.Count > 0;
    public IReadOnlyList<string> Preview { get; private set; } = [];
    public IReadOnlyList<string> Conflicts { get; private set; } = [];

    public bool IsCollectionFullyEnabled(PluginCollection collection) => collection.Members.Count > 0 && collection.Members.All(x => IsEnabled(x.InternalName));

    public void StartCollection(PluginCollection collection, bool enable, bool bypassRules = false)
    {
        Cancel(false);
        var desired = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var conflicts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        planning = (desired, conflicts);
        // Rules are expanded before their trigger. This makes a conflict stop before the requested plugin starts.
        foreach (var member in collection.Members.Where(x => enable || x.DisableWithCollection))
        {
            var name = member.InternalName;
            if (enable && !bypassRules) EnqueueGlobalConflicts(name, collection.Members.Select(x => x.InternalName));
            if (!bypassRules)
            {
                EnqueueMirrorEffects(collection.MirrorRules, name, enable, $"правило «{collection.Name}»");
            }
            Enqueue(name, enable, $"коллекция «{collection.Name}»");
        }
        planning = null;
        Preview = operations.Where(x => FindPlugin(x.Name)?.IsLoaded != x.Enabled)
            .Select(x => $"{(x.Enabled ? "Включить" : "Выключить")} {FindPlugin(x.Name)?.Name ?? x.Name} [{x.Name}] — {x.Source}").ToArray();
        Conflicts = conflicts.OrderBy(x => x).ToArray();
        if (conflicts.Count > 0)
        {
            operations.Clear();
            Status = $"Конфликт в коллекции «{collection.Name}»: {string.Join(", ", conflicts)}. Очередь не запущена.";
            return;
        }
        Status = $"Очередь «{collection.Name}»: {operations.Count} действий.";
    }

    private (Dictionary<string, bool> Desired, HashSet<string> Conflicts)? planning;

    public void StartFavorite(FavoriteLink link, string selected)
    {
        Cancel(false);
        EnqueueGlobalConflicts(selected, link.PluginIds);
        foreach (var id in link.PluginIds.Where(x => !NamesEqual(x, selected)))
        {
            if (IsEnabled(id)) EnqueueMirrorEffects(link.Rules, id, false, $"условие связи «{link.Name}»");
            Enqueue(id, false, $"связь «{link.Name}»");
        }
        if (!IsEnabled(selected))
        {
            EnqueueMirrorEffects(link.Rules, selected, true, $"условие связи «{link.Name}»");
        }
        Enqueue(selected, true, $"связь «{link.Name}»");
        Status = $"Переключение связи «{link.Name}».";
    }

    public void StopFavorite(FavoriteLink link)
    {
        Cancel(false);
        foreach (var id in link.PluginIds)
        {
            if (IsEnabled(id)) EnqueueMirrorEffects(link.Rules, id, false, $"условие связи «{link.Name}»");
            Enqueue(id, false, $"связь «{link.Name}»");
        }
        Status = $"Выключение всех участников связи «{link.Name}».";
    }

    public void StartManual(string pluginName, bool enable, bool bypassRules = false)
    {
        Cancel(false);
        if (enable && !bypassRules) EnqueueGlobalConflicts(pluginName);
        Enqueue(pluginName, enable, "вручную");
        Status = $"Ручное переключение: {pluginName}.";
    }

    /// <summary>One plugin clicked inside a collection: apply only that collection's rules.</summary>
    public void StartFromCollection(PluginCollection collection, string pluginName, bool enable)
    {
        Cancel(false);
        if (enable) EnqueueGlobalConflicts(pluginName, collection.Members.Select(x => x.InternalName));
        EnqueueMirrorEffects(collection.MirrorRules, pluginName, enable, $"правило «{collection.Name}»");
        Enqueue(pluginName, enable, $"коллекция «{collection.Name}»");
        Status = $"Переключение {pluginName} по правилам «{collection.Name}».";
    }

    public void Cancel(bool report = true)
    {
        operations.Clear(); current = null; clock.Reset(); attempts = 0;
        if (report) Status = "Операция отменена.";
    }

    private void Enqueue(string name, bool enabled, string source)
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        if (planning is { } plan)
        {
            if (plan.Desired.TryGetValue(name, out var previous) && previous != enabled) plan.Conflicts.Add(name);
            plan.Desired[name] = enabled;
        }
        // Last explicit state wins; removing an older duplicate keeps a collection deterministic.
        var retained = operations.Where(x => !NamesEqual(x.Name, name)).ToList();
        operations.Clear(); foreach (var item in retained) operations.Enqueue(item);
        operations.Enqueue(new SwitchOperation(name, enabled, source));
    }

    private void EnqueueMirrorEffects(IEnumerable<MirrorRule> rules, string trigger, bool enable, string source)
    {
        foreach (var rule in rules.Where(x => NamesEqual(x.TriggerPlugin, trigger)))
        {
            foreach (var target in rule.DisableWhenEnabled) Enqueue(target, !enable, source);
            foreach (var target in rule.EnableWhenEnabled) Enqueue(target, enable, source);
        }
    }

    private void EnqueueGlobalConflicts(string trigger, IEnumerable<string>? explicitMembers = null)
    {
        foreach (var pair in Plugin.Config.GlobalPairs)
        {
            var other = NamesEqual(pair.PluginA, trigger) ? pair.PluginB
                : NamesEqual(pair.PluginB, trigger) ? pair.PluginA : null;
            if (other is null || explicitMembers?.Any(id => NamesEqual(id, other)) == true) continue;
            Enqueue(other, false, "глобальная связь");
        }
    }

    public void Update(IFramework _)
    {
        if (current is null)
        {
            if (!operations.TryDequeue(out var next)) return;
            current = next; attempts = 0;
            if (FindPlugin(current.Name) is { } installed && installed.IsLoaded == current.Enabled)
            {
                Status = $"Пропущено: {current.Name} уже {(current.Enabled ? "включён" : "выключен")}.";
                current = null;
                return;
            }
            BeginCurrent();
            return;
        }

        if (IsEnabled(current.Name) == current.Enabled)
        {
            if (clock.ElapsedMilliseconds < Plugin.Config.SettleDelayMilliseconds) return;
            Status = $"✓ {current.Name}: {(current.Enabled ? "включён" : "выключен")}.";
            current = null;
            return;
        }

        if (clock.Elapsed.TotalSeconds < Plugin.Config.PerPluginTimeoutSeconds) return;
        if (attempts < Plugin.Config.RetryCount) { BeginCurrent(); return; }
        LastError = $"Не удалось {(current.Enabled ? "включить" : "выключить")} «{current.Name}» за {Plugin.Config.PerPluginTimeoutSeconds} с.";
        Status = "Остановка: " + LastError;
        Plugin.Chat.PrintError("[Коллекции] " + LastError);
        operations.Clear(); current = null;
    }

    private void BeginCurrent()
    {
        if (current is null) return;
        if (FindPlugin(current.Name) is null)
        {
            LastError = $"Плагин «{current.Name}» не найден среди установленных.";
            Status = "Остановка: " + LastError; operations.Clear(); current = null; return;
        }
        attempts++;
        Status = $"{(current.Enabled ? "Включаю" : "Выключаю")} {current.Name}… ожидание подтверждения ({attempts}/{Plugin.Config.RetryCount + 1}).";
        // These are the dedicated Dalamud commands. /xlplugin is not their command prefix.
        SendGameCommand($"/{(current.Enabled ? "xlenableplugin" : "xldisableplugin")} \"{current.Name.Replace("\"", "")}\"");
        clock.Restart();
    }

    public static bool IsEnabled(string name) => FindPlugin(name)?.IsLoaded == true;
    internal static IExposedPlugin? FindPlugin(string name) => Plugin.Interface.InstalledPlugins.FirstOrDefault(p => NamesEqual(p.InternalName, name) || NamesEqual(p.Name, name));
    private static bool NamesEqual(string? a, string? b) => string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);

    private static void SendGameCommand(string command)
    {
        var module = UIModule.Instance();
        if (module == null) return;
        var text = Utf8String.FromString(command);
        module->ProcessChatBoxEntry(text);
        text->Dtor(true);
    }

    private sealed record SwitchOperation(string Name, bool Enabled, string Source);
}
