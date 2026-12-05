using System;
using System.Collections.Generic;

namespace PluginCollectionsManager;

internal sealed record PluginRecommendation(string InternalName, string Reason, string Source);

/// <summary>Curated suggestions only. Never changes plugin states or rules by itself.</summary>
internal static class PluginRecommendations
{
    private static readonly Dictionary<string, PluginRecommendation[]> Entries = new(StringComparer.OrdinalIgnoreCase)
    {
        ["GatherBuddyReborn"] =
        [
            new("vnavmesh", "Автоматическое перемещение при сборе", "GatherBuddyReborn README"),
            new("Lifestream", "Функция возврата домой", "GatherBuddyReborn AutoGather.cs"),
            new("AutoRetainer", "Режим взаимодействия с ретейнерами", "GatherBuddyReborn AutoGather.cs"),
        ],
    };

    internal static IReadOnlyList<PluginRecommendation> For(string internalName) =>
        Entries.TryGetValue(internalName, out var suggestions) ? suggestions : [];
}
