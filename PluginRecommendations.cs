using System;
using System.Collections.Generic;

namespace PluginCollectionsManager;

internal sealed record PluginRecommendation(string InternalName, string Reason);

/// <summary>Curated suggestions only. Never changes plugin states or rules by itself.</summary>
internal static class PluginRecommendations
{
    private static readonly Dictionary<string, PluginRecommendation[]> Entries = new(StringComparer.OrdinalIgnoreCase)
    {
        ["GatherBuddyReborn"] =
        [
            new("vnavmesh", "Автоматическое перемещение при сборе"),
            new("Lifestream", "Функция возврата домой"),
            new("AutoRetainer", "Режим взаимодействия с ретейнерами"),
        ],
    };

    internal static IReadOnlyList<PluginRecommendation> For(string internalName) =>
        Entries.TryGetValue(internalName, out var suggestions) ? suggestions : [];
}
