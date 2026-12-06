using System.Diagnostics;
using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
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
    private readonly Stopwatch completedClock = new();
    private readonly ConcurrentQueue<(string Name, PluginListInvalidationKind Kind)> lifecycleEvents = new();
    private bool lifecycleConfirmed;
    private readonly List<string> completedActions = [];
    private readonly List<string> skippedActions = [];
    private string operationLabel = "";
    public bool HasCompletedReport { get; private set; }
    public string ReportTitle { get; private set; } = "";
    public string ReportDetails { get; private set; } = "";
    public bool ReportIsError { get; private set; }
    public void DismissReport()
    {
        HasCompletedReport = false;
        operationLabel = "";
    }
    public string Status { get; private set; } = "Готов.";
    public string? LastError { get; private set; }
    public bool IsBusy => current is not null || operations.Count > 0;

    public bool IsCollectionFullyEnabled(PluginCollection collection) => collection.Members.Count > 0 && collection.Members.All(x => IsEnabled(x.InternalName));

    public void StartCollection(PluginCollection collection, bool enable, bool bypassRules = false)
    {
        if (RejectWhileBusy()) return;
        Cancel(false);
        var desired = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var conflicts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var memberIds = collection.Members.Select(x => x.InternalName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        planning = (desired, conflicts);
        // Rules are expanded before their trigger. This makes a conflict stop before the requested plugin starts.
        foreach (var member in collection.Members.Where(x => enable || x.DisableWithCollection))
        {
            var name = member.InternalName;
            if (enable && !bypassRules) EnqueueGlobalConflicts(name, memberIds);
            if (!bypassRules)
            {
                EnqueueMirrorEffects(collection.MirrorRules, name, enable, $"правило «{collection.Name}»");
            }
            Enqueue(name, enable, $"коллекция «{collection.Name}»");
        }
        planning = null;
        PrepareOperation($"Коллекция «{collection.Name}»");
        if (conflicts.Count > 0)
        {
            Status = $"Конфликт в коллекции «{collection.Name}»: {string.Join(", ", conflicts)}. Очередь не запущена.";
            SetError(Status);
            Plugin.Chat.PrintError("[Коллекции] " + Status);
            operations.Clear();
            return;
        }
        PutDisablesFirst();
        Status = $"Очередь «{collection.Name}»: {operations.Count} действий.";
    }

    private (Dictionary<string, bool> Desired, HashSet<string> Conflicts)? planning;

    public void StartFavorite(FavoriteLink link, string selected)
    {
        if (RejectWhileBusy()) return;
        Cancel(false);
        EnqueueGlobalConflicts(selected, link.PluginIds.ToHashSet(StringComparer.OrdinalIgnoreCase));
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
        PrepareOperation($"Связь «{link.Name}»");
        PutDisablesFirst();
        Status = $"Переключение связи «{link.Name}».";
    }

    public void StopFavorite(FavoriteLink link)
    {
        if (RejectWhileBusy()) return;
        Cancel(false);
        foreach (var id in link.PluginIds)
        {
            if (IsEnabled(id)) EnqueueMirrorEffects(link.Rules, id, false, $"условие связи «{link.Name}»");
            Enqueue(id, false, $"связь «{link.Name}»");
        }
        PrepareOperation($"Связь «{link.Name}»");
        PutDisablesFirst();
        Status = $"Выключение всех участников связи «{link.Name}».";
    }

    public void StartManual(string pluginName, bool enable, bool bypassRules = false)
    {
        if (RejectWhileBusy()) return;
        Cancel(false);
        if (enable && !bypassRules) EnqueueGlobalConflicts(pluginName);
        Enqueue(pluginName, enable, "вручную");
        PrepareOperation($"Плагин «{pluginName}»");
        PutDisablesFirst();
        Status = $"Ручное переключение: {pluginName}.";
    }

    /// <summary>One plugin clicked inside a collection: apply only that collection's rules.</summary>
    public void StartFromCollection(PluginCollection collection, string pluginName, bool enable)
    {
        if (RejectWhileBusy()) return;
        Cancel(false);
        if (enable) EnqueueGlobalConflicts(pluginName, collection.Members.Select(x => x.InternalName).ToHashSet(StringComparer.OrdinalIgnoreCase));
        EnqueueMirrorEffects(collection.MirrorRules, pluginName, enable, $"правило «{collection.Name}»");
        Enqueue(pluginName, enable, $"коллекция «{collection.Name}»");
        PrepareOperation($"Плагин «{pluginName}» в «{collection.Name}»");
        PutDisablesFirst();
        Status = $"Переключение {pluginName} по правилам «{collection.Name}».";
    }

    public void Cancel(bool report = true)
    {
        operations.Clear();
        if (report) operationLabel = "";
        if (current is not null)
        {
            if (report) Status = $"Следующие действия отменены. Жду завершения операции с {current.Name}.";
            return;
        }
        clock.Reset();
        completedClock.Reset(); lifecycleConfirmed = false;
        while (lifecycleEvents.TryDequeue(out _)) { }
        if (report) Status = "Операция отменена.";
    }

    private bool RejectWhileBusy()
    {
        if (!IsBusy) return false;
        Status = "Дождись завершения текущего переключения или отмени оставшиеся действия.";
        return true;
    }

    private void PrepareOperation(string label)
    {
        operationLabel = label;
        completedActions.Clear(); skippedActions.Clear();
        LastError = null;
        HasCompletedReport = false;
        ReportTitle = ReportDetails = "";
    }

    // Mirrored conditions can enqueue "enable counterpart" before "disable trigger".
    // Always finish all removals before any additions to avoid briefly loading both plugins.
    private void PutDisablesFirst()
    {
        var reordered = operations.Where(x => !x.Enabled).Concat(operations.Where(x => x.Enabled)).ToArray();
        operations.Clear();
        foreach (var item in reordered) operations.Enqueue(item);
    }

    private void SetError(string reason)
    {
        ReportIsError = true;
        HasCompletedReport = true;
        ReportTitle = "Ошибка переключения";
        var pending = operations.Select(x => $"{x.Name} ({x.Source})");
        if (current is not null) pending = pending.Prepend($"{current.Name} ({current.Source})");
        ReportDetails = $"{operationLabel}: {reason}\nВыполнено: {string.Join(", ", completedActions.DefaultIfEmpty("нет"))}.\nНе выполнено: {string.Join(", ", pending.DefaultIfEmpty("нет"))}.";
    }

    private void FinishIfComplete()
    {
        if (IsBusy || HasCompletedReport || operationLabel.Length == 0) return;
        ReportIsError = false;
        HasCompletedReport = true;
        ReportTitle = "Успешно";
        ReportDetails = $"{operationLabel}: выполнено {completedActions.Count}, уже в нужном состоянии {skippedActions.Count}.";
        Status = ReportTitle;
    }

    public void OnActivePluginsChanged(IActivePluginsChangedEventArgs args)
    {
        if (args.Kind is not (PluginListInvalidationKind.Loaded or PluginListInvalidationKind.Unloaded)) return;
        foreach (var name in args.AffectedInternalNames) lifecycleEvents.Enqueue((name, args.Kind));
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

    private void EnqueueGlobalConflicts(string trigger, IReadOnlySet<string>? explicitMembers = null)
    {
        foreach (var pair in Plugin.Config.GlobalPairs)
        {
            var other = NamesEqual(pair.PluginA, trigger) ? pair.PluginB
                : NamesEqual(pair.PluginB, trigger) ? pair.PluginA : null;
            if (other is null || explicitMembers?.Contains(other) == true) continue;
            Enqueue(other, false, "глобальная связь");
        }
    }

    public void Update(IFramework _)
    {
        while (lifecycleEvents.TryDequeue(out var change))
        {
            if (current is null || !NamesEqual(current.Name, change.Name)) continue;
            var completed = current.Enabled ? change.Kind == PluginListInvalidationKind.Loaded
                                            : change.Kind == PluginListInvalidationKind.Unloaded;
            if (!completed) continue;
            lifecycleConfirmed = true;
            completedClock.Restart();
        }
        if (current is null)
        {
            if (!operations.TryDequeue(out var next)) { FinishIfComplete(); return; }
            current = next;
            if (FindPlugin(current.Name) is { } installed && installed.IsLoaded == current.Enabled)
            {
                Status = $"Пропущено: {current.Name} уже {(current.Enabled ? "включён" : "выключен")}.";
                skippedActions.Add(current.Name);
                current = null;
                return;
            }
            BeginCurrent();
            return;
        }

        if (lifecycleConfirmed && IsEnabled(current.Name) == current.Enabled)
        {
            if (completedClock.ElapsedMilliseconds < Plugin.Config.SettleDelayMilliseconds) return;
            Status = $"✓ {current.Name}: {(current.Enabled ? "включён" : "выключен")}.";
            completedActions.Add($"{current.Name} ({(current.Enabled ? "вкл" : "выкл")}, {current.Source})");
            current = null;
            return;
        }

        if (clock.Elapsed.TotalSeconds < Plugin.Config.PerPluginTimeoutSeconds) return;
        // A missing completion event may mean Dalamud is still loading/unloading.
        // Retrying now would overlap lifecycle operations and can crash the game.
        LastError = $"Не подтверждено завершение {(current.Enabled ? "загрузки" : "выгрузки")} «{current.Name}» за {Plugin.Config.PerPluginTimeoutSeconds} с. Очередь остановлена без повторной команды.";
        SetError(LastError);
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
            SetError(LastError);
            Status = "Остановка: " + LastError; operations.Clear(); current = null; return;
        }
        lifecycleConfirmed = false;
        completedClock.Reset();
        while (lifecycleEvents.TryDequeue(out _)) { }
        Status = $"{(current.Enabled ? "Включаю" : "Выключаю")} {current.Name}… ожидание завершения Dalamud.";
        // These are the dedicated Dalamud commands. /xlplugin is not their command prefix.
        SendGameCommand($"/{(current.Enabled ? "xlenableplugin" : "xldisableplugin")} \"{current.Name.Replace("\"", "")}\"");
        clock.Restart();
    }

    public static bool IsEnabled(string name) => FindPlugin(name)?.IsLoaded == true;
    internal static IExposedPlugin? FindPlugin(string name)
    {
        var installed = Plugin.Interface.InstalledPlugins;
        return installed.FirstOrDefault(p => NamesEqual(p.InternalName, name))
               ?? installed.FirstOrDefault(p => NamesEqual(p.Name, name));
    }
    private static bool NamesEqual(string? a, string? b) => string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);

    private static void SendGameCommand(string command)
    {
        var module = UIModule.Instance();
        if (module == null) return;
        var text = Utf8String.FromString(command);
        try { module->ProcessChatBoxEntry(text); }
        finally { text->Dtor(true); }
    }

    private sealed record SwitchOperation(string Name, bool Enabled, string Source);
}
