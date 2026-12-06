using Dalamud.Interface.Windowing;
using Dalamud.Bindings.ImGui;
using System;
using System.Linq;
using System.Collections.Generic;
using System.Numerics;

namespace PluginCollectionsManager;

internal sealed class MainWindow : Window, IDisposable
{
    private readonly Plugin plugin;
    private string collectionSearch = "";
    private string pluginSearch = "";
    private string newCollectionName = "";
    private string newCollectionDescription = "";
    private string collectionNameError = "";
    private bool scrollCollectionsToTop;
    private PluginCollection? deletingCollection;
    private bool deleteCollectionPopupPending;
    private bool globalPairPopupPending;
    private string globalPrimarySearch = "";
    private string globalConflictSearch = "";
    private string globalPrimaryId = "";
    private string globalConflictId = "";
    private int editingCollectionIndex = -1;
    private bool editCollectionPopupPending;
    private string editCollectionName = "";
    private string editCollectionDescription = "";
    private PluginCollection? editingCollectionMembers;
    private bool collectionPickerPending;
    private string collectionPickerSearch = "";
    private readonly HashSet<string> collectionPickerSelected = new(StringComparer.OrdinalIgnoreCase);
    private PluginCollection? editingCollectionConditions;
    private string editingCollectionConditionPlugin = "";
    private string collectionConditionSearch = "";
    private bool collectionConditionEnable;
    private bool collectionConditionPopupPending;
    private string favoriteName = "";
    private string favoriteSearch = "";
    private readonly List<string> favoriteSelected = [];
    private FavoriteLink? editingFavorite;
    private FavoriteLink? renamingFavorite;
    private string renameFavoriteName = "";
    private bool renameFavoritePopupPending;
    private bool favoritePopupPending;
    private string editingFavoritePlugin = "";
    private string favoriteConditionSearch = "";
    private bool favoriteConditionEnable = true;
    private readonly Dictionary<string, string> focusedPlugin = [];
    private readonly Dictionary<string, string> linkSearch = [];
    private readonly Dictionary<string, bool> linkEnableMode = [];
    private readonly Dictionary<string, MirrorDraft> mirrorDrafts = [];
    private readonly Dictionary<string, string> pickerSearches = [];
    private bool enabledFirst = true;
    private readonly Dictionary<string, DateTime> recentlyDisabled = [];
    private readonly Dictionary<string, bool> lastLoaded = [];
    private int pushedThemeColors;

    public MainWindow(Plugin plugin) : base("Менеджер коллекций плагинов###PluginCollectionsManager", ImGuiWindowFlags.NoCollapse)
    {
        this.plugin = plugin;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(1020, 650), MaximumSize = new Vector2(float.MaxValue, float.MaxValue) };
        Size = new Vector2(1180, 780);
        SizeCondition = ImGuiCond.FirstUseEver;
        AllowPinning = true;
        AllowClickthrough = true;
        // The manager itself must load with Dalamud, but its window should never open by itself.
        IsOpen = false;
    }

    public override void Draw()
    {
        ImGui.SetWindowFontScale(1.08f);
        // Keep custom control padding away from Dalamud's title-bar buttons.
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(11, 7));
        if (ImGui.BeginTabBar("tabs"))
        {
            if (ImGui.BeginTabItem("Коллекции")) { DrawCollections(); ImGui.EndTabItem(); }
            if (ImGui.BeginTabItem("Все плагины")) { DrawPlugins(); ImGui.EndTabItem(); }
            if (ImGui.BeginTabItem("Общие настройки")) { DrawSettings(); ImGui.EndTabItem(); }
            ImGui.EndTabBar();
        }
        ImGui.PopStyleVar();
        DrawSwitchReport();
    }

    private void DrawSwitchReport()
    {
        if (!plugin.Queue.HasCompletedReport) return;
        var hostPosition = ImGui.GetWindowPos();
        var hostSize = ImGui.GetWindowSize();
        var width = Math.Min(430f, hostSize.X - 32f);
        ImGui.SetNextWindowPos(hostPosition + new Vector2(hostSize.X - width - 18f, 64f), ImGuiCond.Always);
        ImGui.SetNextWindowSize(new Vector2(width, plugin.Queue.ReportIsError ? 150f : 92f), ImGuiCond.Always);
        ImGui.PushStyleColor(ImGuiCol.WindowBg, plugin.Queue.ReportIsError
            ? new Vector4(.29f, .15f, .20f, .98f) : new Vector4(.13f, .27f, .22f, .98f));
        if (ImGui.Begin("Результат переключения###pcm-switch-report", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoMove))
        {
            ImGui.TextColored(plugin.Queue.ReportIsError ? new Vector4(1f, .69f, .71f, 1) : new Vector4(.62f, .96f, .72f, 1), plugin.Queue.ReportTitle);
            if (plugin.Queue.ReportIsError)
            {
                ImGui.TextWrapped(plugin.Queue.ReportDetails.Split('\n')[0]);
                if (ImGui.SmallButton("Подробнее")) ImGui.OpenPopup("Подробности переключения");
                ImGui.SameLine();
            }
            else ImGui.TextWrapped(plugin.Queue.ReportDetails);
            if (ImGui.SmallButton("Закрыть")) plugin.Queue.DismissReport();
            if (ImGui.BeginPopupModal("Подробности переключения", ImGuiWindowFlags.AlwaysAutoResize))
            {
                ImGui.TextColored(new Vector4(1f, .69f, .71f, 1), plugin.Queue.ReportTitle);
                ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + 540f);
                ImGui.TextWrapped(plugin.Queue.ReportDetails);
                ImGui.PopTextWrapPos();
                if (ImGui.Button("Готово")) ImGui.CloseCurrentPopup();
                ImGui.EndPopup();
            }
        }
        ImGui.End();
        ImGui.PopStyleColor();
    }

    public override void PreDraw()
    {
        pushedThemeColors = 0;
        void Color(ImGuiCol slot, Vector4 value) { ImGui.PushStyleColor(slot, value); pushedThemeColors++; }
        Color(ImGuiCol.WindowBg, new Vector4(.105f, .125f, .165f, .98f));
        Color(ImGuiCol.TitleBg, new Vector4(.14f, .17f, .22f, 1));
        Color(ImGuiCol.TitleBgActive, new Vector4(.17f, .20f, .26f, 1));
        Color(ImGuiCol.ChildBg, new Vector4(.155f, .185f, .24f, 1));
        Color(ImGuiCol.PopupBg, new Vector4(.16f, .19f, .25f, 1));
        Color(ImGuiCol.Border, new Vector4(.32f, .37f, .46f, .9f));
        Color(ImGuiCol.FrameBg, new Vector4(.12f, .15f, .20f, 1));
        Color(ImGuiCol.FrameBgHovered, new Vector4(.21f, .25f, .32f, 1));
        Color(ImGuiCol.FrameBgActive, new Vector4(.25f, .29f, .37f, 1));
        Color(ImGuiCol.Button, new Vector4(.38f, .20f, .27f, 1));
        Color(ImGuiCol.ButtonHovered, new Vector4(.57f, .29f, .38f, 1));
        Color(ImGuiCol.ButtonActive, new Vector4(.67f, .34f, .44f, 1));
        Color(ImGuiCol.Header, new Vector4(.23f, .28f, .36f, 1));
        Color(ImGuiCol.HeaderHovered, new Vector4(.36f, .25f, .33f, 1));
        Color(ImGuiCol.HeaderActive, new Vector4(.46f, .27f, .35f, 1));
        Color(ImGuiCol.Tab, new Vector4(.18f, .22f, .29f, 1));
        Color(ImGuiCol.TabHovered, new Vector4(.48f, .27f, .36f, 1));
        Color(ImGuiCol.TabActive, new Vector4(.48f, .25f, .34f, 1));
        Color(ImGuiCol.CheckMark, new Vector4(.95f, .60f, .66f, 1));
        Color(ImGuiCol.Separator, new Vector4(.37f, .30f, .37f, 1));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(18, 15));
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(12, 10));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 10f);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 7f);
    }

    public override void PostDraw()
    {
        ImGui.PopStyleVar(4);
        ImGui.PopStyleColor(pushedThemeColors);
    }

    private void DrawCollections()
    {
        if (scrollCollectionsToTop) { ImGui.SetScrollY(0); scrollCollectionsToTop = false; }
        ImGui.Spacing();
        ImGui.TextColored(new Vector4(.96f, .88f, .90f, 1), "Коллекции плагинов");
        ImGui.TextDisabled("Включай наборы целиком или переключай избранные связи одним нажатием.");
        var favoriteColumns = FavoriteColumns();
        var favoriteRows = (Plugin.Config.FavoriteLinks.Count + favoriteColumns - 1) / favoriteColumns;
        var favoriteHeight = 68 + favoriteRows * (Plugin.Config.FavoriteMiniMode ? 106 : 186);
        ImGui.BeginChild("favorites-card", new Vector2(0, Math.Max(favoriteHeight, 98)), true, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        DrawFavorites();
        ImGui.EndChild();
        ImGui.Spacing();
        ImGui.TextColored(new Vector4(.93f, .66f, .70f, 1), "Мои коллекции");
        ImGui.SetNextItemWidth(280); ImGui.InputTextWithHint("##collectionsearch", "Поиск коллекций", ref collectionSearch, 100);
        ImGui.SameLine(); if (ImGui.Button("Создать коллекцию")) { collectionNameError = ""; ImGui.OpenPopup("Создать коллекцию"); }
        DrawCreateCollectionDialog();
        ImGui.Spacing();
        for (var index = 0; index < Plugin.Config.Collections.Count; index++)
            if (Plugin.Config.Collections[index].Name.Contains(collectionSearch, StringComparison.OrdinalIgnoreCase)) DrawCollection(Plugin.Config.Collections[index], index);
        DrawEditCollectionDialog();
        DrawCollectionMembersDialog();
        DrawCollectionConditionsDialog();
        DrawDeleteCollectionDialog();
    }

    private void DrawCollection(PluginCollection c, int collectionIndex)
    {
        var membersHeight = c.Members.Sum(member => CollectionMemberHeight(c, member) + 10);
        var collectionHeight = c.Expanded
            ? 112 + (string.IsNullOrWhiteSpace(c.Description) ? 0 : 28) + Math.Max(300, membersHeight)
            : 64;
        ImGui.BeginChild($"collection-card-{collectionIndex}", new Vector2(0, collectionHeight), true, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        if (c.Expanded)
        {
            var headerStart = ImGui.GetCursorScreenPos() - new Vector2(7, 7);
            ImGui.GetWindowDrawList().AddRectFilled(headerStart,
                headerStart + new Vector2(ImGui.GetContentRegionAvail().X + 14, 52),
                ImGui.ColorConvertFloat4ToU32(new Vector4(.25f, .22f, .31f, 1)), 5);
        }
        var loaded = c.Members.Count(x => SwitchQueue.IsEnabled(x.InternalName));
        var fullyEnabled = c.Members.Count > 0 && loaded == c.Members.Count;
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(14, 9));
        var toggleExpanded = ImGui.ArrowButton($"collection-expand-{collectionIndex}", c.Expanded ? ImGuiDir.Down : ImGuiDir.Right);
        ImGui.PopStyleVar();
        if (toggleExpanded) { c.Expanded = !c.Expanded; Plugin.Save(); }
        if (ImGui.IsItemHovered()) ImGui.SetTooltip(c.Expanded ? "Свернуть коллекцию" : "Развернуть коллекцию");
        ImGui.SameLine(); ImGui.Text(c.Name);
        ImGui.SameLine(); if (DrawPencilButton($"edit-{collectionIndex}"))
        {
            editingCollectionIndex = collectionIndex; editCollectionName = c.Name; editCollectionDescription = c.Description;
            editCollectionPopupPending = true;
        }
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Название и описание");
        ImGui.SameLine(); ImGui.TextDisabled($"{loaded} из {c.Members.Count} включено");
        ImGui.SameLine(); ImGui.BeginDisabled(c.Members.Count == 0);
        if (fullyEnabled) ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(.12f, .52f, .38f, 1));
        if (ImGui.SmallButton($"{(fullyEnabled ? "● Выключить" : "● Включить")}###collection-toggle-{collectionIndex}"))
            plugin.Queue.StartCollection(c, !fullyEnabled, ImGui.GetIO().KeyCtrl);
        if (fullyEnabled) ImGui.PopStyleColor();
        ImGui.EndDisabled();
        ImGui.SameLine(ImGui.GetWindowWidth() - 82);
        ImGui.BeginDisabled(collectionIndex == 0);
        if (ImGui.ArrowButton($"collection-up-{collectionIndex}", ImGuiDir.Up))
        { (Plugin.Config.Collections[collectionIndex - 1], Plugin.Config.Collections[collectionIndex]) = (c, Plugin.Config.Collections[collectionIndex - 1]); Plugin.Save(); }
        ImGui.EndDisabled();
        ImGui.SameLine(); ImGui.BeginDisabled(collectionIndex >= Plugin.Config.Collections.Count - 1);
        if (ImGui.ArrowButton($"collection-down-{collectionIndex}", ImGuiDir.Down))
        { (Plugin.Config.Collections[collectionIndex + 1], Plugin.Config.Collections[collectionIndex]) = (c, Plugin.Config.Collections[collectionIndex + 1]); Plugin.Save(); }
        ImGui.EndDisabled();
        if (!c.Expanded) { ImGui.EndChild(); return; }
        if (plugin.Queue.IsBusy)
        {
            if (ImGui.Button("Отменить")) plugin.Queue.Cancel();
        }
        if (!string.IsNullOrWhiteSpace(c.Description)) ImGui.TextDisabled(c.Description);
        if (ImGui.Button($"+ Добавить плагины###collection-open-picker-{collectionIndex}"))
        {
            editingCollectionMembers = c; collectionPickerSearch = ""; collectionPickerSelected.Clear(); collectionPickerPending = true;
        }
        ImGui.SameLine();
        if (DrawProtectedRemoveButton($"Удалить коллекцию###delete-collection-{collectionIndex}"))
        {
            deletingCollection = c;
            deleteCollectionPopupPending = true;
        }
        ImGui.Separator();
        if (ImGui.BeginTable($"collection-content-{collectionIndex}", 2, ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.BordersInnerV))
        {
        ImGui.TableSetupColumn("Плагины", ImGuiTableColumnFlags.WidthStretch, 3f);
        ImGui.TableSetupColumn("Команды", ImGuiTableColumnFlags.WidthStretch, 1f);
        ImGui.TableNextRow(); ImGui.TableNextColumn();
        for (var pluginIndex = 0; pluginIndex < c.Members.Count; pluginIndex++)
        {
            var reordered = false;
            var member = c.Members[pluginIndex];
            var pluginInfo = SwitchQueue.FindPlugin(member.InternalName);
            var name = pluginInfo?.Name ?? "Не найден";
            var on = SwitchQueue.IsEnabled(member.InternalName);
            var globalPartners = GlobalCounterparts(member.InternalName).ToList();
            var background = on ? new Vector4(.15f, .27f, .25f, 1) : new Vector4(.28f, .20f, .25f, 1);
            ImGui.PushStyleColor(ImGuiCol.ChildBg, background);
            var mirror = c.MirrorRules.FirstOrDefault(x => x.TriggerPlugin.Equals(member.InternalName, StringComparison.OrdinalIgnoreCase));
            ImGui.BeginChild($"collection-member-{collectionIndex}-{pluginIndex}", new Vector2(0, CollectionMemberHeight(c, member)), true, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
            if (ImGui.BeginTable($"member-line-{collectionIndex}-{pluginIndex}", 4, ImGuiTableFlags.SizingStretchProp))
            {
            ImGui.TableSetupColumn("Иконка", ImGuiTableColumnFlags.WidthFixed, 32);
            ImGui.TableSetupColumn("Статус", ImGuiTableColumnFlags.WidthFixed, 96);
            ImGui.TableSetupColumn("Название", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("Порядок", ImGuiTableColumnFlags.WidthFixed, 72);
            ImGui.TableNextRow(); ImGui.TableNextColumn(); DrawPluginIcon(pluginInfo, false);
            ImGui.TableNextColumn();
            if (DrawSwitch($"member-{c.Name}-{member.InternalName}", on))
            {
                if (ImGui.GetIO().KeyCtrl) plugin.Queue.StartManual(member.InternalName, !on, true);
                else plugin.Queue.StartFromCollection(c, member.InternalName, !on);
            }
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Обычный клик применяет правила этой коллекции. Ctrl-клик переключает только этот плагин.");
            ImGui.TableNextColumn(); ImGui.Text(name);
            if (!name.Equals(member.InternalName, StringComparison.OrdinalIgnoreCase)) { ImGui.SameLine(); ImGui.TextDisabled(member.InternalName); }
            ImGui.SameLine();
            var removeMember = DrawProtectedTrashButton($"remove-{c.Name}-{member.InternalName}");
            if (pluginInfo is not null) DrawOpenPluginButton(pluginInfo, $"member-{collectionIndex}-{pluginIndex}");
            if (removeMember) { c.Members.RemoveAt(pluginIndex); Plugin.Save(); ImGui.EndTable(); ImGui.EndChild(); ImGui.PopStyleColor(); break; }
            ImGui.TableNextColumn();
            ImGui.BeginDisabled(pluginIndex == 0);
            if (ImGui.ArrowButton($"member-up-{collectionIndex}-{pluginIndex}", ImGuiDir.Up))
            { (c.Members[pluginIndex - 1], c.Members[pluginIndex]) = (member, c.Members[pluginIndex - 1]); Plugin.Save(); reordered = true; }
            ImGui.EndDisabled();
            ImGui.SameLine(); ImGui.BeginDisabled(pluginIndex >= c.Members.Count - 1);
            if (ImGui.ArrowButton($"member-down-{collectionIndex}-{pluginIndex}", ImGuiDir.Down))
            { (c.Members[pluginIndex + 1], c.Members[pluginIndex]) = (member, c.Members[pluginIndex + 1]); Plugin.Save(); reordered = true; }
            ImGui.EndDisabled();
            ImGui.EndTable();
            }
            if (ImGui.BeginTable($"member-detail-{collectionIndex}-{pluginIndex}", 2, ImGuiTableFlags.SizingFixedFit))
            {
                ImGui.TableSetupColumn("С коллекцией", ImGuiTableColumnFlags.WidthFixed, 220);
                ImGui.TableSetupColumn("Условия", ImGuiTableColumnFlags.WidthStretch);
                ImGui.TableNextRow(); ImGui.TableNextColumn();
                var disableWithCollection = member.DisableWithCollection;
                if (ImGui.Checkbox($"Выкл. с коллекцией###disable-{c.Name}-{member.InternalName}", ref disableWithCollection))
                { member.DisableWithCollection = disableWithCollection; Plugin.Save(); }
                if (ImGui.IsItemHovered()) ImGui.SetTooltip("Галочка: выключать вместе с коллекцией. Без галочки: включать с коллекцией, но оставлять включённым при её выключении.");
                ImGui.TableNextColumn();
                if (ImGui.SmallButton($"{(globalPartners.Count > 0 ? "+ Другие условия" : "+ Условия")}###focus-{collectionIndex}-{member.InternalName}"))
                {
                    editingCollectionConditions = c; editingCollectionConditionPlugin = member.InternalName;
                    collectionConditionSearch = ""; collectionConditionEnable = false; collectionConditionPopupPending = true;
                }
                if (mirror is not null)
                {
                    if (ImGui.BeginTable($"member-effects-{collectionIndex}-{pluginIndex}", 2, ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.BordersInnerV))
                    {
                        ImGui.TableSetupColumn("При включении", ImGuiTableColumnFlags.WidthFixed, 185);
                        ImGui.TableSetupColumn("При выключении", ImGuiTableColumnFlags.WidthFixed, 185);
                        ImGui.TableNextRow(); ImGui.TableNextColumn();
                        ImGui.TextDisabled("При включении:");
                        foreach (var target in mirror.EnableWhenEnabled) ImGui.TextColored(new Vector4(.60f, .94f, .77f, 1), $"Вкл. {PluginLabel(target)}");
                        foreach (var target in mirror.DisableWhenEnabled) ImGui.TextColored(new Vector4(.93f, .66f, .70f, 1), $"Выкл. {PluginLabel(target)}");
                        ImGui.TableNextColumn(); ImGui.TextDisabled("При выключении:");
                        foreach (var target in mirror.EnableWhenEnabled) ImGui.TextColored(new Vector4(.93f, .66f, .70f, 1), $"Выкл. {PluginLabel(target)}");
                        foreach (var target in mirror.DisableWhenEnabled) ImGui.TextColored(new Vector4(.60f, .94f, .77f, 1), $"Вкл. {PluginLabel(target)}");
                        ImGui.EndTable();
                    }
                }
                ImGui.EndTable();
            }
            foreach (var globalPartner in globalPartners)
            {
                var partnerInCollection = c.Members.Any(x => x.InternalName.Equals(globalPartner, StringComparison.OrdinalIgnoreCase));
                ImGui.TextColored(partnerInCollection ? new Vector4(.75f, .78f, .84f, 1) : new Vector4(.93f, .66f, .70f, 1),
                    partnerInCollection ? $"Оба в коллекции — глобальная связь с {PluginLabel(globalPartner)} здесь не применяется"
                                        : $"Глобальная связь: при включении выключить {PluginLabel(globalPartner)}");
            }
            ImGui.EndChild(); ImGui.PopStyleColor();
            if (reordered) break;
        }
        ImGui.TableNextColumn();
        DrawCollectionChatCommands(c, collectionIndex);
        ImGui.EndTable();
        }
        ImGui.EndChild();
    }

    private static int CollectionMemberHeight(PluginCollection collection, CollectionPlugin member)
    {
        var rule = collection.MirrorRules.FirstOrDefault(x => x.TriggerPlugin.Equals(member.InternalName, StringComparison.OrdinalIgnoreCase));
        var baseHeight = rule is null ? 105 : Math.Clamp(105 + (rule.EnableWhenEnabled.Count + rule.DisableWhenEnabled.Count) * 24, 150, 360);
        return baseHeight + GlobalCounterparts(member.InternalName).Count() * 28;
    }

    private static void DrawCollectionChatCommands(PluginCollection collection, int index)
    {
        ImGui.TextColored(new Vector4(.93f, .66f, .70f, 1), "Команды для макроса");
        foreach (var (action, label) in new[] { ("on", "Включить"), ("off", "Выключить"), ("toggle", "Переключить") })
        {
            var command = $"/plugincollections {action} \"{collection.Name}\"";
            ImGui.Text(label);
            ImGui.SameLine();
            if (ImGui.SmallButton($"Копировать###copy-command-{index}-{action}")) ImGui.SetClipboardText(command);
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Скопировать команду");
            ImGui.TextWrapped(command);
        }
    }

    private void DrawDeleteCollectionDialog()
    {
        if (deleteCollectionPopupPending) { ImGui.OpenPopup("Удалить коллекцию?"); deleteCollectionPopupPending = false; }
        if (!ImGui.BeginPopupModal("Удалить коллекцию?", ImGuiWindowFlags.AlwaysAutoResize)) return;
        var target = deletingCollection;
        if (target is null) { ImGui.CloseCurrentPopup(); ImGui.EndPopup(); return; }
        ImGui.TextWrapped($"Удалить коллекцию «{target.Name}» и её настройки? Установленные плагины останутся на месте.");
        if (ImGui.Button("Удалить коллекцию"))
        {
            Plugin.Config.Collections.Remove(target);
            if (ReferenceEquals(editingCollectionMembers, target)) editingCollectionMembers = null;
            if (ReferenceEquals(editingCollectionConditions, target)) editingCollectionConditions = null;
            deletingCollection = null;
            Plugin.Save();
            ImGui.CloseCurrentPopup();
        }
        ImGui.SameLine();
        if (ImGui.Button("Отмена")) { deletingCollection = null; ImGui.CloseCurrentPopup(); }
        ImGui.EndPopup();
    }

    private static bool DrawPencilButton(string id)
    {
        var clicked = ImGui.InvisibleButton($"##{id}", new Vector2(26, 26));
        var top = ImGui.GetItemRectMin();
        var color = ImGui.ColorConvertFloat4ToU32(new Vector4(.93f, .66f, .70f, 1));
        var draw = ImGui.GetWindowDrawList();
        draw.AddLine(top + new Vector2(7, 19), top + new Vector2(18, 8), color, 3);
        draw.AddLine(top + new Vector2(5, 21), top + new Vector2(8, 20), color, 2);
        draw.AddLine(top + new Vector2(16, 6), top + new Vector2(20, 10), color, 2);
        return clicked;
    }

    private static bool DrawProtectedTrashButton(string id)
    {
        var held = ImGui.GetIO().KeyCtrl && ImGui.GetIO().KeyShift;
        var clicked = ImGui.InvisibleButton($"##{id}", new Vector2(26, 26));
        var top = ImGui.GetItemRectMin();
        var color = ImGui.ColorConvertFloat4ToU32(held ? new Vector4(.98f, .67f, .73f, 1) : new Vector4(.64f, .54f, .60f, 1));
        var draw = ImGui.GetWindowDrawList();
        draw.AddRect(top + new Vector2(7, 9), top + new Vector2(19, 21), color, 1, 0, 2);
        draw.AddLine(top + new Vector2(5, 7), top + new Vector2(21, 7), color, 2);
        draw.AddLine(top + new Vector2(10, 5), top + new Vector2(16, 5), color, 2);
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Убрать из коллекции: удерживай Ctrl + Shift и нажми на корзину.");
        return held && clicked;
    }

    private static bool DrawProtectedRemoveButton(string label)
    {
        var shortcutHeld = ImGui.GetIO().KeyCtrl && ImGui.GetIO().KeyShift;
        ImGui.BeginDisabled(!shortcutHeld);
        var clicked = ImGui.SmallButton(label);
        ImGui.EndDisabled();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip("Для удаления удерживай Ctrl + Shift.");
        return clicked && shortcutHeld;
    }

    private void DrawCollectionMembersDialog()
    {
        if (collectionPickerPending) { ImGui.OpenPopup("Добавить плагины в коллекцию"); collectionPickerPending = false; }
        ImGui.SetNextWindowSize(new Vector2(800, 520), ImGuiCond.Appearing);
        if (!ImGui.BeginPopupModal("Добавить плагины в коллекцию")) return;
        var collection = editingCollectionMembers;
        if (collection is null) { ImGui.CloseCurrentPopup(); ImGui.EndPopup(); return; }
        ImGui.TextColored(new Vector4(.96f, .86f, .89f, 1), $"Коллекция: {collection.Name}");
        ImGui.TextDisabled("Отметь нужные плагины слева, затем сохрани список.");
        ImGui.SetNextItemWidth(420);
        ImGui.InputTextWithHint("##collection-picker-search", "Поиск по названию, ID или репозиторию", ref collectionPickerSearch, 160);
        if (ImGui.BeginTable("collection-picker-columns", 2, ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.BordersInnerV))
        {
            ImGui.TableSetupColumn("Все плагины", ImGuiTableColumnFlags.WidthStretch, 1.15f);
            ImGui.TableSetupColumn("Выбрано", ImGuiTableColumnFlags.WidthStretch, .85f);
            ImGui.TableNextRow(); ImGui.TableNextColumn();
            ImGui.TextColored(new Vector4(.93f, .66f, .70f, 1), "Установленные плагины");
            ImGui.BeginChild("collection-picker-results", new Vector2(0, 285), true);
            var query = collectionPickerSearch.Trim();
            var available = Plugin.Interface.InstalledPlugins
                .Where(item => !collection.Members.Any(member => member.InternalName.Equals(item.InternalName, StringComparison.OrdinalIgnoreCase)))
                .Where(item => query.Length == 0 || item.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                               || item.InternalName.Contains(query, StringComparison.OrdinalIgnoreCase)
                               || PluginMetadata.InstalledFrom(item).Contains(query, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(item => item.IsLoaded).ThenBy(item => item.Name).ThenBy(item => item.InternalName);
            foreach (var item in available)
            {
                DrawPluginIcon(item);
                var picked = collectionPickerSelected.Contains(item.InternalName);
                if (ImGui.Selectable($"{item.Name}###collection-pick-{item.InternalName}", picked, ImGuiSelectableFlags.DontClosePopups))
                { if (!collectionPickerSelected.Add(item.InternalName)) collectionPickerSelected.Remove(item.InternalName); }
                ImGui.TextDisabled($"{item.InternalName} · {PluginMetadata.InstalledFrom(item)}");
                ImGui.Separator();
            }
            ImGui.EndChild();
            ImGui.TableNextColumn();
            ImGui.TextColored(new Vector4(.93f, .66f, .70f, 1), $"Выбрано: {collectionPickerSelected.Count}");
            ImGui.BeginChild("collection-picker-selected", new Vector2(0, 285), true);
            foreach (var id in collectionPickerSelected.ToList())
            {
                DrawPluginIcon(SwitchQueue.FindPlugin(id));
                ImGui.Text(PluginLabel(id));
                ImGui.SameLine(); if (ImGui.SmallButton($"Убрать###collection-unpick-{id}")) collectionPickerSelected.Remove(id);
                ImGui.Separator();
            }
            if (collectionPickerSelected.Count == 0) ImGui.TextDisabled("Выбранные плагины появятся здесь.");
            ImGui.EndChild();
            ImGui.EndTable();
        }
        var conflictingPairs = Plugin.Config.GlobalPairs.Where(pair =>
            collectionPickerSelected.Contains(pair.PluginA) || collectionPickerSelected.Contains(pair.PluginB))
            .Where(pair => collectionPickerSelected.Contains(pair.PluginA) || collection.Members.Any(x => x.InternalName.Equals(pair.PluginA, StringComparison.OrdinalIgnoreCase)))
            .Where(pair => collectionPickerSelected.Contains(pair.PluginB) || collection.Members.Any(x => x.InternalName.Equals(pair.PluginB, StringComparison.OrdinalIgnoreCase))).ToList();
        if (conflictingPairs.Count > 0)
            ImGui.TextWrapped($"Глобальная связь: {string.Join("; ", conflictingPairs.Select(pair => $"{PluginLabel(pair.PluginA)} / {PluginLabel(pair.PluginB)}"))}. Добавить обоих для совместного включения? Удерживай Ctrl и нажми «Сохранить».");
        ImGui.BeginDisabled(collectionPickerSelected.Count == 0 || (conflictingPairs.Count > 0 && !ImGui.GetIO().KeyCtrl));
        if (ImGui.Button($"Сохранить ({collectionPickerSelected.Count})"))
        {
            foreach (var id in collectionPickerSelected)
                if (!collection.Members.Any(member => member.InternalName.Equals(id, StringComparison.OrdinalIgnoreCase)))
                    collection.Members.Add(new CollectionPlugin { InternalName = id });
            Plugin.Save(); collectionPickerSelected.Clear(); editingCollectionMembers = null; ImGui.CloseCurrentPopup();
        }
        ImGui.EndDisabled();
        ImGui.SameLine(); if (ImGui.Button("Отмена")) { collectionPickerSelected.Clear(); editingCollectionMembers = null; ImGui.CloseCurrentPopup(); }
        ImGui.EndPopup();
    }

    private void DrawCollectionConditionsDialog()
    {
        if (collectionConditionPopupPending) { ImGui.OpenPopup("Условия плагина в коллекции"); collectionConditionPopupPending = false; }
        ImGui.SetNextWindowSize(new Vector2(740, 550), ImGuiCond.Appearing);
        if (!ImGui.BeginPopupModal("Условия плагина в коллекции")) return;
        var collection = editingCollectionConditions;
        if (collection is null) { ImGui.CloseCurrentPopup(); ImGui.EndPopup(); return; }
        var selectedId = editingCollectionConditionPlugin;
        var inheritedPartners = GlobalCounterparts(selectedId)
            .Where(partner => !collection.Members.Any(member => member.InternalName.Equals(partner, StringComparison.OrdinalIgnoreCase)))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        ImGui.TextColored(new Vector4(.96f, .86f, .89f, 1), $"{collection.Name} · {PluginLabel(selectedId)}");
        ImGui.TextDisabled("Условия работают при переключении этого плагина в коллекции. При выключении действия обратные.");
        if (inheritedPartners.Length > 0)
            ImGui.TextWrapped($"Глобальная связь уже выключает: {string.Join(", ", inheritedPartners.Select(PluginLabel))}. Здесь добавляй только другие условия.");
        if (ImGui.Button($"{(!collectionConditionEnable ? "● " : "○ ")}И выключить###collection-condition-off")) collectionConditionEnable = false;
        ImGui.SameLine(); if (ImGui.Button($"{(collectionConditionEnable ? "● " : "○ ")}И включить###collection-condition-on")) collectionConditionEnable = true;
        var rule = collection.MirrorRules.FirstOrDefault(x => x.TriggerPlugin.Equals(selectedId, StringComparison.OrdinalIgnoreCase));
        var selected = collectionConditionEnable ? rule?.EnableWhenEnabled : rule?.DisableWhenEnabled;
        ImGui.TextColored(collectionConditionEnable ? new Vector4(.60f, .94f, .77f, 1) : new Vector4(.93f, .66f, .70f, 1), collectionConditionEnable ? "Включать вместе:" : "Выключать вместе:");
        if (selected is null || selected.Count == 0) ImGui.TextDisabled("Пока ничего не добавлено.");
        else foreach (var id in selected.ToList())
        {
            if (DrawProtectedRemoveButton($"{PluginLabel(id)} ×###collection-condition-remove-{id}"))
            {
                selected.Remove(id);
                if (rule is not null && rule.EnableWhenEnabled.Count + rule.DisableWhenEnabled.Count == 0) collection.MirrorRules.Remove(rule);
                Plugin.Save();
            }
            ImGui.SameLine();
        }
        ImGui.NewLine();
        if (collectionConditionEnable)
        {
            var suggestions = PluginRecommendations.For(selectedId);
            if (suggestions.Count > 0)
            {
                ImGui.TextColored(new Vector4(.93f, .66f, .70f, 1), "Рекомендуемое");
                foreach (var suggestion in suggestions)
                {
                    var item = SwitchQueue.FindPlugin(suggestion.InternalName);
                    if (item is null || item.InternalName.Equals(selectedId, StringComparison.OrdinalIgnoreCase)
                        || inheritedPartners.Contains(item.InternalName, StringComparer.OrdinalIgnoreCase)) continue;
                    var already = selected?.Contains(item.InternalName, StringComparer.OrdinalIgnoreCase) == true;
                    ImGui.BeginDisabled(already);
                    if (ImGui.SmallButton($"+ {item.Name}###collection-condition-recommended-{item.InternalName}"))
                    { AddLink(collection.MirrorRules, selectedId, item.InternalName, true); rule = collection.MirrorRules.FirstOrDefault(x => x.TriggerPlugin.Equals(selectedId, StringComparison.OrdinalIgnoreCase)); selected = rule?.EnableWhenEnabled; }
                    ImGui.EndDisabled();
                    ImGui.SameLine(); ImGui.TextDisabled($"рекомендуемое · {suggestion.Reason}");
                }
            }
        }
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##collection-condition-search", "Поиск по названию, ID или репозиторию", ref collectionConditionSearch, 160);
        ImGui.BeginChild("collection-condition-results", new Vector2(0, 180), true);
        var query = collectionConditionSearch.Trim();
        var matches = Plugin.Interface.InstalledPlugins
            .Where(item => !item.InternalName.Equals(selectedId, StringComparison.OrdinalIgnoreCase))
            .Where(item => !inheritedPartners.Contains(item.InternalName, StringComparer.OrdinalIgnoreCase))
            .Where(item => query.Length == 0 || item.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                           || item.InternalName.Contains(query, StringComparison.OrdinalIgnoreCase)
                           || PluginMetadata.InstalledFrom(item).Contains(query, StringComparison.OrdinalIgnoreCase))
            .OrderBy(item => item.Name).ThenBy(item => item.InternalName);
        foreach (var item in matches)
        {
            DrawPluginIcon(item);
            var already = selected?.Contains(item.InternalName, StringComparer.OrdinalIgnoreCase) == true;
            ImGui.BeginDisabled(already);
            if (ImGui.Selectable($"{item.Name} [{item.InternalName}]###collection-condition-pick-{item.InternalName}", already, ImGuiSelectableFlags.DontClosePopups))
            { AddLink(collection.MirrorRules, selectedId, item.InternalName, collectionConditionEnable); rule = collection.MirrorRules.FirstOrDefault(x => x.TriggerPlugin.Equals(selectedId, StringComparison.OrdinalIgnoreCase)); selected = collectionConditionEnable ? rule?.EnableWhenEnabled : rule?.DisableWhenEnabled; }
            ImGui.EndDisabled();
            ImGui.TextDisabled(PluginMetadata.InstalledFrom(item));
            ImGui.Separator();
        }
        ImGui.EndChild();
        if (ImGui.Button("Готово")) { editingCollectionConditions = null; ImGui.CloseCurrentPopup(); }
        ImGui.EndPopup();
    }

    private void DrawFavorites()
    {
        ImGui.TextColored(new Vector4(.93f, .52f, .58f, 1), "Избранные связи");
        ImGui.SameLine(); if (ImGui.SmallButton("＋ Создать связь")) ImGui.OpenPopup("Создать избранную связь");
        ImGui.SameLine();
        if (ImGui.SmallButton(Plugin.Config.FavoriteMiniMode ? "Мини ●  Полный ○" : "Мини ○  Полный ●"))
        { Plugin.Config.FavoriteMiniMode = !Plugin.Config.FavoriteMiniMode; Plugin.Save(); }
        var columns = FavoriteColumns();
        var tableOpen = ImGui.BeginTable("favorite-grid", columns, ImGuiTableFlags.SizingStretchSame);
        foreach (var link in Plugin.Config.FavoriteLinks.ToList())
        {
            var index = Plugin.Config.FavoriteLinks.IndexOf(link);
            if (tableOpen) { ImGui.TableNextColumn(); }
            ImGui.BeginChild($"favorite-link-{index}", new Vector2(0, Plugin.Config.FavoriteMiniMode ? 98 : 178), true);
            ImGui.TextColored(new Vector4(.96f, .86f, .89f, 1), link.Name);
            if (!Plugin.Config.FavoriteMiniMode) { ImGui.SameLine(); if (ImGui.SmallButton($"Выкл. все###favorite-off-{index}")) plugin.Queue.StopFavorite(link); }
            ImGui.SameLine(); if (ImGui.SmallButton($"Имя###favorite-rename-{index}"))
            { renamingFavorite = link; renameFavoriteName = link.Name; renameFavoritePopupPending = true; }
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Переименовать избранную связь");
            ImGui.SameLine(); if (DrawProtectedRemoveButton($"Удалить###favorite-delete-{index}"))
            {
                if (ReferenceEquals(editingFavorite, link)) editingFavorite = null;
                if (ReferenceEquals(renamingFavorite, link)) renamingFavorite = null;
                Plugin.Config.FavoriteLinks.Remove(link); Plugin.Save(); ImGui.EndChild(); continue;
            }
            if (Plugin.Config.FavoriteMiniMode && link.PluginIds.Count == 2)
            {
                DrawFavoriteMiniSide(link, link.PluginIds[0], index, 0);
                ImGui.SameLine(); ImGui.TextDisabled("⇄"); ImGui.SameLine();
                DrawFavoriteMiniSide(link, link.PluginIds[1], index, 1);
            }
            else if (link.PluginIds.Count == 2 && ImGui.BeginTable($"favorite-pair-{index}", 2, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.BordersInnerV))
            {
                ImGui.TableNextRow();
                for (var side = 0; side < 2; side++)
                {
                    ImGui.TableNextColumn();
                    DrawFavoriteSide(link, link.PluginIds[side], index, side);
                }
                ImGui.EndTable();
                if (link.PluginIds.Count(SwitchQueue.IsEnabled) > 1) ImGui.TextColored(new Vector4(.98f, .73f, .49f, 1), "Оба плагина включены — выбери нужную сторону.");
            }
            else
            {
                var sideIndex = 0;
                foreach (var id in link.PluginIds) DrawFavoriteSide(link, id, index, sideIndex++);
            }
            ImGui.EndChild();
        }
        if (tableOpen) ImGui.EndTable();
        DrawRenameFavoriteDialog();
        if (favoritePopupPending) { ImGui.OpenPopup("Условия избранной связи"); favoritePopupPending = false; }
        if (editingFavorite is not null) DrawFavoriteConditionsDialog();
        ImGui.SetNextWindowSize(new Vector2(760, 440), ImGuiCond.Appearing);
        if (!ImGui.BeginPopupModal("Создать избранную связь")) return;
        ImGui.TextDisabled("Выбери два плагина. Нажатие на один включит его и выключит второй.");
        ImGui.SetNextItemWidth(380); ImGui.InputTextWithHint("##favorite-name", "Название связи", ref favoriteName, 100);
        if (ImGui.BeginTable("favorite-picker-columns", 2, ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.BordersInnerV))
        {
            ImGui.TableSetupColumn("Поиск", ImGuiTableColumnFlags.WidthStretch, 1.15f);
            ImGui.TableSetupColumn("Выбрано", ImGuiTableColumnFlags.WidthStretch, .85f);
            ImGui.TableNextRow(); ImGui.TableNextColumn();
            ImGui.TextColored(new Vector4(.93f, .66f, .70f, 1), "Найти плагин");
            ImGui.SetNextItemWidth(-1); ImGui.InputTextWithHint("##favorite-search", "Имя, ID или репозиторий", ref favoriteSearch, 120);
            ImGui.BeginChild("favorite-results", new Vector2(0, 220), true);
            var query = favoriteSearch.Trim();
            if (query.Length < 2) ImGui.TextDisabled("Введи минимум два символа для поиска.");
            else
            {
                var matches = Plugin.Interface.InstalledPlugins.Where(x => x.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || x.InternalName.Contains(query, StringComparison.OrdinalIgnoreCase) || PluginMetadata.InstalledFrom(x).Contains(query, StringComparison.OrdinalIgnoreCase)).Take(20).ToList();
                if (matches.Count == 0) ImGui.TextDisabled("Ничего не найдено.");
                foreach (var item in matches)
                {
                    DrawPluginIcon(item);
                    var isSelected = favoriteSelected.Contains(item.InternalName, StringComparer.OrdinalIgnoreCase);
                    ImGui.BeginDisabled(!isSelected && favoriteSelected.Count >= 2);
                    if (ImGui.Selectable($"{item.Name} [{item.InternalName}]###favorite-pick-{item.InternalName}", isSelected, ImGuiSelectableFlags.DontClosePopups))
                    { if (!isSelected) favoriteSelected.Add(item.InternalName); favoriteSearch = ""; }
                    ImGui.EndDisabled();
                    var source = PluginMetadata.InstalledFrom(item);
                    if (!string.IsNullOrWhiteSpace(source)) { ImGui.Indent(38); ImGui.TextDisabled(source); ImGui.Unindent(38); }
                    ImGui.Separator();
                }
            }
            ImGui.EndChild();
            ImGui.TableNextColumn();
            ImGui.TextColored(new Vector4(.93f, .66f, .70f, 1), $"В этой связи · {favoriteSelected.Count} из 2");
            ImGui.BeginChild("favorite-picked", new Vector2(0, 220), true);
            foreach (var id in favoriteSelected.ToList())
            {
                var installed = SwitchQueue.FindPlugin(id);
                DrawPluginIcon(installed);
                ImGui.Text(installed?.Name ?? id);
                ImGui.SameLine(); if (ImGui.SmallButton($"Убрать###favorite-unpick-{id}")) favoriteSelected.Remove(id);
                ImGui.TextDisabled($"{id} · {(installed is null ? "не найден" : PluginMetadata.InstalledFrom(installed))}");
                ImGui.Separator();
            }
            if (favoriteSelected.Count == 0) ImGui.TextDisabled("Выбранные плагины появятся здесь.");
            ImGui.EndChild();
            ImGui.EndTable();
        }
        ImGui.BeginDisabled(string.IsNullOrWhiteSpace(favoriteName) || favoriteSelected.Count != 2);
        if (ImGui.Button("Создать связь"))
        {
            Plugin.Config.FavoriteLinks.Add(new FavoriteLink { Name = favoriteName.Trim(), PluginIds = [.. favoriteSelected] });
            Plugin.Save(); favoriteName = favoriteSearch = ""; favoriteSelected.Clear(); ImGui.CloseCurrentPopup();
        }
        ImGui.EndDisabled();
        ImGui.SameLine(); if (ImGui.Button("Отмена")) ImGui.CloseCurrentPopup();
        ImGui.EndPopup();
    }

    private int FavoriteColumns()
    {
        var width = ImGui.GetContentRegionAvail().X;
        return Plugin.Config.FavoriteMiniMode ? Math.Clamp((int)(width / 270), 1, 4) : Math.Clamp((int)(width / 440), 1, 2);
    }

    private void DrawRenameFavoriteDialog()
    {
        if (renameFavoritePopupPending) { ImGui.OpenPopup("Переименовать избранную связь"); renameFavoritePopupPending = false; }
        ImGui.SetNextWindowSize(new Vector2(430, 165), ImGuiCond.Appearing);
        if (!ImGui.BeginPopupModal("Переименовать избранную связь")) return;
        ImGui.Text("Название связи");
        ImGui.SetNextItemWidth(-1); ImGui.InputText("##rename-favorite-name", ref renameFavoriteName, 100);
        ImGui.BeginDisabled(renamingFavorite is null || string.IsNullOrWhiteSpace(renameFavoriteName));
        if (ImGui.Button("Сохранить") && renamingFavorite is not null)
        { renamingFavorite.Name = renameFavoriteName.Trim(); Plugin.Save(); renamingFavorite = null; ImGui.CloseCurrentPopup(); }
        ImGui.EndDisabled();
        ImGui.SameLine(); if (ImGui.Button("Отмена")) { renamingFavorite = null; ImGui.CloseCurrentPopup(); }
        ImGui.EndPopup();
    }

    private void DrawFavoriteMiniSide(FavoriteLink link, string id, int linkIndex, int side)
    {
        var item = SwitchQueue.FindPlugin(id);
        var active = SwitchQueue.IsEnabled(id);
        var color = active ? new Vector4(.13f, .43f, .33f, 1) : new Vector4(.43f, .23f, .29f, 1);
        ImGui.PushStyleColor(ImGuiCol.Button, color);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, active ? new Vector4(.20f, .58f, .43f, 1) : new Vector4(.60f, .31f, .39f, 1));
        if (ImGui.Button($"##favorite-mini-{linkIndex}-{side}", new Vector2(38, 38))) plugin.Queue.StartFavorite(link, id);
        var corner = ImGui.GetItemRectMin();
        var icon = item is not null ? plugin.Icons.Get(item) : null;
        var draw = ImGui.GetWindowDrawList();
        if (icon is not null) draw.AddImage(icon.Handle, corner + new Vector2(5, 5), corner + new Vector2(33, 33));
        else
        {
            var label = item?.IsDev == true ? "DEV" : "PLG";
            draw.AddText(corner + new Vector2(3, 10), ImGui.ColorConvertFloat4ToU32(new Vector4(1, 1, 1, 1)), label);
        }
        if (ImGui.IsItemHovered()) ImGui.SetTooltip($"{PluginLabel(id)} · {(active ? "включён" : "выключен")}\nНажми, чтобы переключить связь");
        ImGui.PopStyleColor(2);
    }

    private void DrawFavoriteSide(FavoriteLink link, string id, int linkIndex, int side)
    {
        var active = SwitchQueue.IsEnabled(id);
        var anotherActive = link.PluginIds.Any(x => !x.Equals(id, StringComparison.OrdinalIgnoreCase) && SwitchQueue.IsEnabled(x));
        var background = active ? new Vector4(.16f, .29f, .26f, 1) : anotherActive ? new Vector4(.29f, .20f, .24f, 1) : new Vector4(.19f, .22f, .28f, 1);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, background);
        ImGui.BeginChild($"favorite-side-{linkIndex}-{side}", new Vector2(0, 112), true);
        DrawPluginIcon(SwitchQueue.FindPlugin(id));
        ImGui.PushStyleColor(ImGuiCol.Button, active ? new Vector4(.16f, .50f, .39f, 1) : new Vector4(.46f, .26f, .34f, 1));
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, active ? new Vector4(.21f, .62f, .49f, 1) : new Vector4(.61f, .32f, .42f, 1));
        if (ImGui.Button($"{PluginLabel(id)}###favorite-pick-{linkIndex}-{side}", new Vector2(-1, 26))) plugin.Queue.StartFavorite(link, id);
        ImGui.PopStyleColor(2);
        ImGui.TextColored(active ? new Vector4(.60f, .94f, .77f, 1) : new Vector4(.93f, .66f, .70f, 1), active ? "● Вкл" : "○ Выкл");
        ImGui.SameLine();
        if (ImGui.SmallButton($"＋ Условия###favorite-conditions-{linkIndex}-{side}"))
        {
            editingFavorite = link; editingFavoritePlugin = id; favoriteConditionSearch = ""; favoriteConditionEnable = true; favoritePopupPending = true;
        }
        var rule = link.Rules.FirstOrDefault(x => x.TriggerPlugin.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (rule is not null)
        {
            foreach (var target in rule.EnableWhenEnabled) { ImGui.TextColored(new Vector4(.60f, .94f, .77f, 1), $"+ {PluginLabel(target)}"); ImGui.SameLine(); }
            foreach (var target in rule.DisableWhenEnabled) { ImGui.TextColored(new Vector4(.93f, .66f, .70f, 1), $"Выкл. {PluginLabel(target)}"); ImGui.SameLine(); }
            ImGui.NewLine();
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();
    }

    private void DrawFavoriteConditionsDialog()
    {
        var link = editingFavorite;
        if (link is null) return;
        ImGui.SetNextWindowSize(new Vector2(700, 520), ImGuiCond.Appearing);
        if (!ImGui.BeginPopupModal("Условия избранной связи")) { editingFavorite = null; return; }
        ImGui.TextColored(new Vector4(.96f, .86f, .89f, 1), $"Условия для {PluginLabel(editingFavoritePlugin)}");
        ImGui.TextDisabled("При выборе этого плагина дополнительные действия выполняются после выключения второй стороны.");
        if (ImGui.Button($"{(favoriteConditionEnable ? "● " : "○ ")}И включить###favorite-tab-on")) favoriteConditionEnable = true;
        ImGui.SameLine(); if (ImGui.Button($"{(!favoriteConditionEnable ? "● " : "○ ")}И выключить###favorite-tab-off")) favoriteConditionEnable = false;
        var rule = link.Rules.FirstOrDefault(x => x.TriggerPlugin.Equals(editingFavoritePlugin, StringComparison.OrdinalIgnoreCase));
        var selected = favoriteConditionEnable ? rule?.EnableWhenEnabled : rule?.DisableWhenEnabled;
        ImGui.TextColored(favoriteConditionEnable ? new Vector4(.60f, .94f, .77f, 1) : new Vector4(.93f, .66f, .70f, 1), favoriteConditionEnable ? "Включать вместе:" : "Выключать вместе:");
        if (selected is null || selected.Count == 0) ImGui.TextDisabled("Пока ничего не добавлено.");
        else foreach (var id in selected.ToList())
        {
            if (DrawProtectedRemoveButton($"{PluginLabel(id)}  ×###favorite-condition-remove-{id}"))
            {
                selected.Remove(id);
                if (rule is not null && rule.EnableWhenEnabled.Count + rule.DisableWhenEnabled.Count == 0) link.Rules.Remove(rule);
                Plugin.Save();
            }
            ImGui.SameLine();
        }
        ImGui.NewLine();
        if (favoriteConditionEnable)
        {
            var suggestions = PluginRecommendations.For(editingFavoritePlugin);
            if (suggestions.Count > 0)
            {
                ImGui.TextColored(new Vector4(.93f, .66f, .70f, 1), "Рекомендуемое");
                foreach (var suggestion in suggestions)
                {
                    var item = SwitchQueue.FindPlugin(suggestion.InternalName);
                    if (item is null || link.PluginIds.Contains(item.InternalName, StringComparer.OrdinalIgnoreCase)) continue;
                    var already = selected?.Contains(item.InternalName, StringComparer.OrdinalIgnoreCase) == true;
                    ImGui.BeginDisabled(already);
                    if (ImGui.SmallButton($"+ {item.Name}###favorite-recommended-{item.InternalName}")) { AddLink(link.Rules, editingFavoritePlugin, item.InternalName, true); rule = link.Rules.FirstOrDefault(x => x.TriggerPlugin.Equals(editingFavoritePlugin, StringComparison.OrdinalIgnoreCase)); selected = rule?.EnableWhenEnabled; }
                    ImGui.EndDisabled();
                    ImGui.SameLine(); ImGui.TextDisabled($"рекомендуемое · {suggestion.Reason}{(already ? " · добавлено" : "")}");
                }
            }
        }
        ImGui.SetNextItemWidth(-1); ImGui.InputTextWithHint("##favorite-condition-search", "Поиск по названию, ID или репозиторию", ref favoriteConditionSearch, 160);
        ImGui.BeginChild("favorite-condition-results", new Vector2(0, 230), true);
        var query = favoriteConditionSearch.Trim();
        if (query.Length < 2) ImGui.TextDisabled("Введи минимум два символа.");
        else
        {
            var matches = Plugin.Interface.InstalledPlugins.Where(x => !link.PluginIds.Contains(x.InternalName, StringComparer.OrdinalIgnoreCase) && (x.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || x.InternalName.Contains(query, StringComparison.OrdinalIgnoreCase) || PluginMetadata.InstalledFrom(x).Contains(query, StringComparison.OrdinalIgnoreCase))).Take(20).ToList();
            if (matches.Count == 0) ImGui.TextDisabled("Ничего не найдено.");
            foreach (var item in matches)
            {
                DrawPluginIcon(item);
                if (ImGui.Selectable($"{item.Name} [{item.InternalName}]###favorite-condition-pick-{item.InternalName}", false, ImGuiSelectableFlags.DontClosePopups))
                { AddLink(link.Rules, editingFavoritePlugin, item.InternalName, favoriteConditionEnable); favoriteConditionSearch = ""; }
                ImGui.TextDisabled(PluginMetadata.InstalledFrom(item));
                ImGui.Separator();
            }
        }
        ImGui.EndChild();
        if (ImGui.Button("Готово")) { ImGui.CloseCurrentPopup(); editingFavorite = null; }
        ImGui.EndPopup();
    }

    private void DrawPlugins()
    {
        ImGui.TextDisabled("Переключай плагины вручную или добавляй их в коллекции.");
        ImGui.SetNextItemWidth(320); ImGui.InputTextWithHint("##pluginsearch", "Поиск установленных плагинов", ref pluginSearch, 120);
        ImGui.SameLine(); if (DrawSwitch("enabled-first", enabledFirst)) enabledFirst = !enabledFirst;
        ImGui.SameLine(); ImGui.TextDisabled("Включённые сверху");
        ImGui.SameLine();
        var showRepositories = Plugin.Config.ShowRepositories;
        if (DrawSwitch("show-repositories", showRepositories)) { Plugin.Config.ShowRepositories = !showRepositories; Plugin.Save(); }
        ImGui.SameLine(); ImGui.TextDisabled("Отображать репо");
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Скрывает адреса и кнопки копирования. Поиск по репозиторию остаётся доступен.");
        foreach (var state in Plugin.Interface.InstalledPlugins)
        {
            if (lastLoaded.TryGetValue(state.InternalName, out var wasLoaded) && wasLoaded && !state.IsLoaded) recentlyDisabled[state.InternalName] = DateTime.UtcNow;
            if (state.IsLoaded) recentlyDisabled.Remove(state.InternalName);
            lastLoaded[state.InternalName] = state.IsLoaded;
        }
        foreach (var p in Plugin.Interface.InstalledPlugins.Where(x => x.Name.Contains(pluginSearch, StringComparison.OrdinalIgnoreCase) || x.InternalName.Contains(pluginSearch, StringComparison.OrdinalIgnoreCase) || PluginMetadata.InstalledFrom(x).Contains(pluginSearch, StringComparison.OrdinalIgnoreCase)).OrderBy(x => enabledFirst && !x.IsLoaded && !(recentlyDisabled.TryGetValue(x.InternalName, out var at) && (DateTime.UtcNow - at).TotalSeconds < 4)).ThenBy(x => x.Name).ThenBy(x => x.InternalName))
        {
            var on = p.IsLoaded;
            var source = PluginMetadata.InstalledFrom(p);
            DrawPluginIcon(p);
            if (DrawSwitch($"switch-{p.InternalName}", on)) plugin.Queue.StartManual(p.InternalName, !on, ImGui.GetIO().KeyCtrl);
            ImGui.SameLine(); ImGui.Text(p.Name);
            DrawOpenPluginButton(p, $"list-{p.InternalName}");
            if (Plugin.Config.Collections.Count > 0)
            {
                ImGui.SameLine();
                var popupId = $"add-to-collection-{p.InternalName}";
                if (ImGui.SmallButton($"+ в коллекцию###open-{p.InternalName}")) ImGui.OpenPopup(popupId);
                if (ImGui.BeginPopup(popupId))
                {
                    ImGui.TextDisabled($"Добавить «{p.Name}» в:");
                    ImGui.Separator();
                    foreach (var collection in Plugin.Config.Collections)
                    {
                        var added = collection.Members.Any(x => x.InternalName.Equals(p.InternalName, StringComparison.OrdinalIgnoreCase));
                        var partners = GlobalCounterparts(p.InternalName).Where(id => collection.Members.Any(x => x.InternalName.Equals(id, StringComparison.OrdinalIgnoreCase))).ToList();
                        if (ImGui.MenuItem(collection.Name, "", added, !added && (partners.Count == 0 || ImGui.GetIO().KeyCtrl)))
                        {
                            collection.Members.Add(new CollectionPlugin { InternalName = p.InternalName });
                            Plugin.Save();
                            ImGui.CloseCurrentPopup();
                        }
                        if (!added && partners.Count > 0)
                            ImGui.TextDisabled($"Связь с {string.Join(", ", partners.Select(PluginLabel))}. Ctrl+клик: добавить обоих.");
                    }
                    ImGui.EndPopup();
                }
            }
            if (!p.Name.Equals(p.InternalName, StringComparison.OrdinalIgnoreCase)) { ImGui.SameLine(); ImGui.TextDisabled(p.InternalName); }
            if (Plugin.Config.ShowRepositories && !string.IsNullOrWhiteSpace(source))
            {
                ImGui.Indent(38);
                var official = source.Equals("OFFICIAL", StringComparison.OrdinalIgnoreCase);
                ImGui.TextDisabled(official ? "Репозиторий: официальный" : $"Репозиторий: {(source.Length > 70 ? source[..67] + "…" : source)}");
                if (ImGui.IsItemHovered()) ImGui.SetTooltip(source);
                if (!official) { ImGui.SameLine(); if (ImGui.SmallButton($"Скопировать репо###copy-repo-{p.InternalName}")) ImGui.SetClipboardText(source); }
                ImGui.Unindent(38);
            }
            ImGui.Separator();
        }
    }

    private void DrawSettings()
    {
        DrawGlobalPairsSettings();
        ImGui.Separator();
        ImGui.Text("Server Bar");
        var showServerBar = Plugin.Config.ShowServerBar;
        if (ImGui.Checkbox("Показывать кнопку в Server Bar", ref showServerBar))
        {
            Plugin.Config.ShowServerBar = showServerBar;
            plugin.UpdateServerBar();
            Plugin.Save();
        }
        if (showServerBar)
        {
            var mode = (int)Plugin.Config.ServerBarDisplay;
            if (ImGui.Combo("Вид кнопки", ref mode, new[] { "Иконка", "Текст", "Иконка и текст" }, 3))
            {
                Plugin.Config.ServerBarDisplay = (ServerBarDisplayMode)mode;
                plugin.UpdateServerBar();
                Plugin.Save();
            }
            ImGui.TextDisabled("Значок Server Bar взят из игрового шрифта; иконка плагина отображается в каталоге Dalamud.");
        }
        ImGui.Separator();
        var timeout = Plugin.Config.PerPluginTimeoutSeconds; if (ImGui.SliderInt("Таймаут подтверждения, сек.", ref timeout, 3, 60)) { Plugin.Config.PerPluginTimeoutSeconds = timeout; Plugin.Save(); }
        var settle = Plugin.Config.SettleDelayMilliseconds; if (ImGui.SliderInt("Пауза после подтверждения, мс", ref settle, 0, 2000)) { Plugin.Config.SettleDelayMilliseconds = settle; Plugin.Save(); }
        ImGui.Separator(); ImGui.TextWrapped("Менеджер ждёт фактический статус после каждой команды. При таймауте очередь останавливается: последующие плагины не переключаются.");
        if (!string.IsNullOrEmpty(plugin.Queue.LastError)) ImGui.TextColored(new Vector4(1, .4f, .35f, 1), plugin.Queue.LastError);
    }

    private static IEnumerable<string> GlobalCounterparts(string id)
    {
        foreach (var pair in Plugin.Config.GlobalPairs)
        {
            if (pair.PluginA.Equals(id, StringComparison.OrdinalIgnoreCase)) yield return pair.PluginB;
            else if (pair.PluginB.Equals(id, StringComparison.OrdinalIgnoreCase)) yield return pair.PluginA;
        }
    }

    private void DrawGlobalPairsSettings()
    {
        ImGui.TextColored(new Vector4(.93f, .66f, .70f, 1), "Глобальные связи");
        ImGui.TextDisabled("При включении одного плагина выключается его пара. Выключение не включает пару обратно.");
        if (ImGui.Button("+ Добавить связь"))
        {
            globalPrimaryId = globalConflictId = globalPrimarySearch = globalConflictSearch = "";
            globalPairPopupPending = true;
        }
        foreach (var pair in Plugin.Config.GlobalPairs.ToList())
        {
            ImGui.Text($"{PluginLabel(pair.PluginA)}  /  {PluginLabel(pair.PluginB)}");
            ImGui.SameLine();
            if (DrawProtectedRemoveButton($"Удалить###global-pair-{pair.PluginA}-{pair.PluginB}"))
            { Plugin.Config.GlobalPairs.Remove(pair); Plugin.Save(); }
        }
        DrawGlobalPairDialog();
    }

    private void DrawGlobalPairDialog()
    {
        if (globalPairPopupPending) { ImGui.OpenPopup("Добавить глобальную связь"); globalPairPopupPending = false; }
        ImGui.SetNextWindowSize(new Vector2(850, 500), ImGuiCond.Appearing);
        if (!ImGui.BeginPopupModal("Добавить глобальную связь")) return;
        ImGui.TextDisabled("Выбери основной плагин и его конфликтующую пару. Связь работает в обе стороны.");
        if (ImGui.BeginTable("global-pair-columns", 2, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.BordersInnerV))
        {
            ImGui.TableNextRow(); ImGui.TableNextColumn();
            DrawGlobalPairColumn("Основной плагин", "primary", ref globalPrimarySearch, ref globalPrimaryId, globalConflictId);
            ImGui.TableNextColumn();
            DrawGlobalPairColumn("Конфликт", "conflict", ref globalConflictSearch, ref globalConflictId, globalPrimaryId);
            ImGui.EndTable();
        }
        var valid = !string.IsNullOrWhiteSpace(globalPrimaryId) && !string.IsNullOrWhiteSpace(globalConflictId)
                    && !globalPrimaryId.Equals(globalConflictId, StringComparison.OrdinalIgnoreCase)
                    && !Plugin.Config.GlobalPairs.Any(pair =>
                        pair.PluginA.Equals(globalPrimaryId, StringComparison.OrdinalIgnoreCase) && pair.PluginB.Equals(globalConflictId, StringComparison.OrdinalIgnoreCase)
                        || pair.PluginA.Equals(globalConflictId, StringComparison.OrdinalIgnoreCase) && pair.PluginB.Equals(globalPrimaryId, StringComparison.OrdinalIgnoreCase));
        if (!valid && globalPrimaryId.Length > 0 && globalConflictId.Length > 0)
            ImGui.TextDisabled("Такая связь уже есть или выбран один и тот же плагин.");
        ImGui.BeginDisabled(!valid);
        if (ImGui.Button("Сохранить связь"))
        {
            Plugin.Config.GlobalPairs.Add(new PluginPair { PluginA = globalPrimaryId, PluginB = globalConflictId });
            Plugin.Save();
            ImGui.CloseCurrentPopup();
        }
        ImGui.EndDisabled();
        ImGui.SameLine(); if (ImGui.Button("Отмена")) ImGui.CloseCurrentPopup();
        ImGui.EndPopup();
    }

    private void DrawGlobalPairColumn(string title, string scope, ref string query, ref string selectedId, string otherId)
    {
        ImGui.TextColored(new Vector4(.93f, .66f, .70f, 1), title);
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint($"##global-{scope}-search", "Имя, ID или репозиторий", ref query, 160);
        ImGui.Text(selectedId.Length == 0 ? "Не выбран" : $"Выбран: {PluginLabel(selectedId)}");
        ImGui.BeginChild($"global-{scope}-results", new Vector2(0, 285), true);
        var filter = query;
        foreach (var item in Plugin.Interface.InstalledPlugins
                     .Where(x => filter.Length == 0 || x.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)
                         || x.InternalName.Contains(filter, StringComparison.OrdinalIgnoreCase)
                         || PluginMetadata.InstalledFrom(x).Contains(filter, StringComparison.OrdinalIgnoreCase))
                     .OrderBy(x => x.Name).ThenBy(x => x.InternalName).Take(80))
        {
            DrawPluginIcon(item);
            var selected = selectedId.Equals(item.InternalName, StringComparison.OrdinalIgnoreCase);
            ImGui.BeginDisabled(item.InternalName.Equals(otherId, StringComparison.OrdinalIgnoreCase));
            if (ImGui.Selectable($"{item.Name} [{item.InternalName}]###global-{scope}-{item.InternalName}", selected)) selectedId = item.InternalName;
            ImGui.EndDisabled();
            ImGui.TextDisabled(PluginMetadata.InstalledFrom(item));
            ImGui.Separator();
        }
        ImGui.EndChild();
    }

    private static void DrawOpenPluginButton(Dalamud.Plugin.IExposedPlugin target, string id)
    {
        if (!target.HasMainUi && !target.HasConfigUi) return;
        ImGui.SameLine();
        ImGui.BeginDisabled(!target.IsLoaded);
        if (ImGui.SmallButton($"Открыть###open-ui-{id}")) Plugin.OpenPluginUi(target);
        ImGui.EndDisabled();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(!target.IsLoaded ? "Сначала включи плагин" : target.HasMainUi ? "Открыть главное окно" : "Открыть окно настроек");
    }

    private void DrawSearchableFocus(string scope, IEnumerable<string> ids)
    {
        linkSearch.TryGetValue(scope, out var search); search ??= "";
        ImGui.SetNextItemWidth(400); ImGui.InputTextWithHint($"##focus-search-{scope}", "Поиск по названию, ID или репозиторию", ref search, 160);
        linkSearch[scope] = search;
        if (search.Length < 2) return;
        foreach (var id in ids.Where(x => SwitchQueue.FindPlugin(x) is { } p && (p.Name.Contains(search, StringComparison.OrdinalIgnoreCase) || p.InternalName.Contains(search, StringComparison.OrdinalIgnoreCase) || PluginMetadata.InstalledFrom(p).Contains(search, StringComparison.OrdinalIgnoreCase))).Distinct(StringComparer.OrdinalIgnoreCase).Take(12))
            if (ImGui.Selectable($"{PluginLabel(id)} [{id}]  {PluginMetadata.InstalledFrom(SwitchQueue.FindPlugin(id)!)}###focus-pick-{scope}-{id}")) { focusedPlugin[scope] = id; linkSearch[scope] = ""; }
    }

    private void DrawFocusedLinks(string scope, string selected, List<MirrorRule> rules, IEnumerable<string>? excludedTargets = null)
    {
        ImGui.Separator();
        ImGui.TextColored(new Vector4(.93f, .66f, .70f, 1), $"Связи: {PluginLabel(selected)} [{selected}]");
        var rule = rules.FirstOrDefault(x => x.TriggerPlugin.Equals(selected, StringComparison.OrdinalIgnoreCase));
        if (rule is not null)
        {
            DrawLinkGroup("При включении — выключить", rule.DisableWhenEnabled, rule, rules, scope, selected);
            DrawLinkGroup("При включении — включить", rule.EnableWhenEnabled, rule, rules, scope, selected);
        }
        else ImGui.TextDisabled("Связей пока нет.");
        ImGui.TextDisabled("При выключении действия выполняются наоборот.");
        var include = !linkEnableMode.TryGetValue(scope, out var savedMode) || savedMode;
        ImGui.Text("Добавить условие:"); ImGui.SameLine();
        if (ImGui.SmallButton($"{(include ? "● " : "○ ")}И включить###link-mode-on-{scope}")) { include = true; linkEnableMode[scope] = true; }
        ImGui.SameLine();
        if (ImGui.SmallButton($"{(!include ? "● " : "○ ")}И выключить###link-mode-off-{scope}")) { include = false; linkEnableMode[scope] = false; }
        if (include)
        {
            var suggestions = PluginRecommendations.For(selected);
            if (suggestions.Count > 0)
            {
                ImGui.TextColored(new Vector4(.93f, .66f, .70f, 1), "Рекомендуемое");
                foreach (var suggestion in suggestions)
                {
                    var recommended = SwitchQueue.FindPlugin(suggestion.InternalName);
                    var excluded = excludedTargets?.Contains(suggestion.InternalName, StringComparer.OrdinalIgnoreCase) == true;
                    var alreadyAdded = rule?.EnableWhenEnabled.Contains(suggestion.InternalName, StringComparer.OrdinalIgnoreCase) == true;
                    ImGui.BeginDisabled(recommended is null || excluded || alreadyAdded);
                    if (ImGui.SmallButton($"+ {recommended?.Name ?? suggestion.InternalName}###recommended-{scope}-{selected}-{suggestion.InternalName}"))
                    { AddLink(rules, selected, suggestion.InternalName, true); rule = rules.FirstOrDefault(x => x.TriggerPlugin.Equals(selected, StringComparison.OrdinalIgnoreCase)); }
                    ImGui.EndDisabled();
                    ImGui.SameLine(); ImGui.TextDisabled($"рекомендуемое · {suggestion.Reason}{(recommended is null ? " · не установлен" : alreadyAdded ? " · добавлено" : "")}");
                    if (ImGui.IsItemHovered()) ImGui.SetTooltip($"Источник: {suggestion.Source}");
                }
            }
        }
        DrawSearchableFocus($"target-{scope}", Plugin.Interface.InstalledPlugins.Select(x => x.InternalName).Where(x => !x.Equals(selected, StringComparison.OrdinalIgnoreCase) && (excludedTargets is null || !excludedTargets.Contains(x, StringComparer.OrdinalIgnoreCase))));
        if (!focusedPlugin.TryGetValue($"target-{scope}", out var target) || string.IsNullOrEmpty(target)) return;
        ImGui.Text($"Выбрано: {PluginLabel(target)}"); ImGui.SameLine();
        if (ImGui.Button($"Добавить в «И {(include ? "включить" : "выключить")}»###link-add-{scope}"))
        { AddLink(rules, selected, target, include); focusedPlugin.Remove($"target-{scope}"); }
    }

    private static void DrawLinkGroup(string title, List<string> ids, MirrorRule rule, List<MirrorRule> rules, string scope, string selected)
    {
        ImGui.Text(title);
        foreach (var id in ids.ToList())
        {
            ImGui.SameLine(); if (DrawProtectedRemoveButton($"{PluginLabel(id)}  ×###link-remove-{scope}-{selected}-{id}"))
            { ids.Remove(id); if (rule.DisableWhenEnabled.Count + rule.EnableWhenEnabled.Count == 0) rules.Remove(rule); Plugin.Save(); }
        }
    }

    private static void AddLink(List<MirrorRule> rules, string selected, string target, bool enable)
    {
        var rule = rules.FirstOrDefault(x => x.TriggerPlugin.Equals(selected, StringComparison.OrdinalIgnoreCase));
        if (rule is null) { rule = new MirrorRule { TriggerPlugin = selected }; rules.Add(rule); }
        rule.DisableWhenEnabled.RemoveAll(x => x.Equals(target, StringComparison.OrdinalIgnoreCase));
        rule.EnableWhenEnabled.RemoveAll(x => x.Equals(target, StringComparison.OrdinalIgnoreCase));
        (enable ? rule.EnableWhenEnabled : rule.DisableWhenEnabled).Add(target);
        Plugin.Save();
    }

    private static bool DrawSwitch(string id, bool enabled)
    {
        ImGui.PushStyleColor(ImGuiCol.Button, enabled ? new Vector4(.12f, .52f, .38f, 1) : new Vector4(.30f, .33f, .38f, 1));
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, enabled ? new Vector4(.18f, .65f, .47f, 1) : new Vector4(.42f, .46f, .52f, 1));
        var clicked = ImGui.SmallButton($"{(enabled ? "●  ВКЛ" : "○  ВЫКЛ")}###toggle-{id}");
        ImGui.PopStyleColor(2);
        return clicked;
    }

    private void DrawPluginIcon(Dalamud.Plugin.IExposedPlugin? item, bool inline = true)
    {
        // Reserve a fixed icon column even if an icon is missing or the row is clipped.
        var icon = item is not null && ImGui.IsRectVisible(new Vector2(26, 26)) ? plugin.Icons.Get(item) : null;
        if (icon is not null) ImGui.Image(icon.Handle, new Vector2(26, 26));
        else
        {
            var start = ImGui.GetCursorScreenPos();
            ImGui.Dummy(new Vector2(26, 26));
            var dev = item?.IsDev == true;
            var label = dev ? "DEV" : "PLG";
            var fill = ImGui.ColorConvertFloat4ToU32(dev ? new Vector4(.48f, .29f, .22f, 1) : new Vector4(.22f, .32f, .44f, 1));
            var ink = ImGui.ColorConvertFloat4ToU32(new Vector4(.95f, .94f, .96f, 1));
            var draw = ImGui.GetWindowDrawList();
            draw.AddRectFilled(start, start + new Vector2(26, 26), fill, 5);
            var size = ImGui.CalcTextSize(label);
            draw.AddText(start + (new Vector2(26, 26) - size) / 2, ink, label);
            if (ImGui.IsItemHovered()) ImGui.SetTooltip(dev ? "Dev-плагин без иконки" : "Плагин без иконки");
        }
        if (inline) ImGui.SameLine();
    }

    private void DrawMirrorRules(List<MirrorRule> rules, string id)
    {
        if (!mirrorDrafts.TryGetValue(id, out var draft)) mirrorDrafts[id] = draft = new MirrorDraft();
        ImGui.TextDisabled("При включении A: выключить первый список, включить второй. При выключении A — наоборот.");
        for (var i = 0; i < rules.Count; i++)
        {
            var rule = rules[i];
            ImGui.TextWrapped($"{PluginLabel(rule.TriggerPlugin)} → выключить: {string.Join(", ", rule.DisableWhenEnabled.Select(PluginLabel))}; включить: {string.Join(", ", rule.EnableWhenEnabled.Select(PluginLabel))}");
            ImGui.SameLine(); if (DrawProtectedRemoveButton($"Удалить###mirror-{id}-{i}")) { rules.RemoveAt(i); Plugin.Save(); break; }
        }
        DrawPluginPicker($"A##mirror-{id}", ref draft.Trigger);
        DrawPluginPicker($"Выключить при включении A##mirror-{id}", ref draft.TargetOff);
        ImGui.SameLine();
        if (ImGui.SmallButton($"+ в выключаемые###mirror-off-{id}") && ValidMirrorTarget(draft, draft.TargetOff)) { draft.Off.Add(draft.TargetOff); draft.TargetOff = ""; }
        ImGui.TextDisabled($"Выключить: {string.Join(", ", draft.Off.Select(PluginLabel))}");
        DrawPluginPicker($"Включить при включении A##mirror-{id}", ref draft.TargetOn);
        ImGui.SameLine();
        if (ImGui.SmallButton($"+ во включаемые###mirror-on-{id}") && ValidMirrorTarget(draft, draft.TargetOn)) { draft.On.Add(draft.TargetOn); draft.TargetOn = ""; }
        ImGui.TextDisabled($"Включить: {string.Join(", ", draft.On.Select(PluginLabel))}");
        if (ImGui.Button($"Сохранить зеркальное правило###mirror-save-{id}") && !string.IsNullOrEmpty(draft.Trigger) && draft.Off.Count + draft.On.Count > 0)
        {
            rules.Add(new MirrorRule { TriggerPlugin = draft.Trigger, DisableWhenEnabled = [.. draft.Off], EnableWhenEnabled = [.. draft.On] });
            draft.Clear(); Plugin.Save();
        }
        ImGui.SameLine(); if (ImGui.SmallButton($"Очистить выбор###mirror-clear-{id}")) draft.Clear();
    }

    private static bool ValidMirrorTarget(MirrorDraft draft, string target) => !string.IsNullOrEmpty(target) && !target.Equals(draft.Trigger, StringComparison.OrdinalIgnoreCase) && !draft.Off.Contains(target, StringComparer.OrdinalIgnoreCase) && !draft.On.Contains(target, StringComparer.OrdinalIgnoreCase);
    private static string PluginLabel(string id) => SwitchQueue.FindPlugin(id)?.Name ?? id;

    private sealed class MirrorDraft
    {
        public string Trigger = "", TargetOff = "", TargetOn = "";
        public readonly List<string> Off = [], On = [];
        public void Clear() { Trigger = TargetOff = TargetOn = ""; Off.Clear(); On.Clear(); }
    }

    private void DrawPluginPicker(string label, ref string selected)
    {
        ImGui.SetNextItemWidth(240);
        var current = SwitchQueue.FindPlugin(selected);
        if (!ImGui.BeginCombo(label, current is null ? "Выбрать плагин" : $"{current.Name} [{current.InternalName}]")) return;
        pickerSearches.TryGetValue(label, out var query);
        query ??= "";
        ImGui.SetNextItemWidth(310);
        ImGui.InputTextWithHint($"##picker-search-{label}", "Поиск: имя, ID, репозиторий", ref query, 160);
        pickerSearches[label] = query;
        foreach (var item in Plugin.Interface.InstalledPlugins.Where(x => x.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || x.InternalName.Contains(query, StringComparison.OrdinalIgnoreCase) || PluginMetadata.InstalledFrom(x).Contains(query, StringComparison.OrdinalIgnoreCase)).OrderBy(x => x.Name).ThenBy(x => x.InternalName).Take(30))
            if (ImGui.Selectable($"{item.Name} [{item.InternalName}]  {PluginMetadata.InstalledFrom(item)}###pick-{label}-{item.InternalName}", selected.Equals(item.InternalName, StringComparison.OrdinalIgnoreCase))) { selected = item.InternalName; pickerSearches[label] = ""; }
        ImGui.EndCombo();
    }

    private void DrawCreateCollectionDialog()
    {
        if (!ImGui.BeginPopupModal("Создать коллекцию", ImGuiWindowFlags.AlwaysAutoResize)) return;
        ImGui.Text("Название *"); ImGui.SetNextItemWidth(330); ImGui.InputText("##new-name", ref newCollectionName, 100);
        ImGui.Text("Описание"); ImGui.SetNextItemWidth(330); ImGui.InputTextMultiline("##new-description", ref newCollectionDescription, 300, new Vector2(330, 60));
        if (!string.IsNullOrEmpty(collectionNameError)) ImGui.TextColored(new Vector4(1, .4f, .35f, 1), collectionNameError);
        if (ImGui.Button("Создать"))
        {
            var name = newCollectionName.Trim();
            if (string.IsNullOrWhiteSpace(name)) collectionNameError = "Название обязательно.";
            else if (Plugin.Config.Collections.Any(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) collectionNameError = "Коллекция с таким названием уже есть.";
            else
            {
                Plugin.Config.Collections.Insert(0, new PluginCollection { Name = name, Description = newCollectionDescription.Trim() });
                scrollCollectionsToTop = true;
                Plugin.Save();
                newCollectionName = newCollectionDescription = collectionNameError = ""; ImGui.CloseCurrentPopup();
            }
        }
        ImGui.SameLine(); if (ImGui.Button("Отмена")) { collectionNameError = ""; ImGui.CloseCurrentPopup(); }
        ImGui.EndPopup();
    }

    private void DrawEditCollectionDialog()
    {
        if (editCollectionPopupPending) { ImGui.OpenPopup("Название и описание коллекции"); editCollectionPopupPending = false; }
        if (!ImGui.BeginPopupModal("Название и описание коллекции", ImGuiWindowFlags.AlwaysAutoResize)) return;
        ImGui.Text("Название *"); ImGui.SetNextItemWidth(330); ImGui.InputText("##edit-name", ref editCollectionName, 100);
        ImGui.Text("Описание"); ImGui.SetNextItemWidth(330); ImGui.InputTextMultiline("##edit-description", ref editCollectionDescription, 300, new Vector2(330, 60));
        if (ImGui.Button("Сохранить") && editingCollectionIndex >= 0 && editingCollectionIndex < Plugin.Config.Collections.Count && !string.IsNullOrWhiteSpace(editCollectionName))
        {
            var c = Plugin.Config.Collections[editingCollectionIndex]; c.Name = editCollectionName.Trim(); c.Description = editCollectionDescription.Trim(); Plugin.Save();
            ImGui.CloseCurrentPopup();
        }
        ImGui.SameLine(); if (ImGui.Button("Отмена")) ImGui.CloseCurrentPopup();
        ImGui.EndPopup();
    }

    public void Dispose() { }


}
