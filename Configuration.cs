using Dalamud.Configuration;
using System;
using System.Collections.Generic;

namespace PluginCollectionsManager;

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;
    public bool IsOpen { get; set; } = true;
    public int PerPluginTimeoutSeconds { get; set; } = 15;
    public int RetryCount { get; set; } = 1;
    public int SettleDelayMilliseconds { get; set; } = 250;
    public bool ShowRepositories { get; set; } = true;
    public bool ShowServerBar { get; set; } = true;
    public ServerBarDisplayMode ServerBarDisplay { get; set; } = ServerBarDisplayMode.IconAndText;
    public bool FavoriteMiniMode { get; set; }
    public List<PluginCollection> Collections { get; set; } = [];
    public List<PluginPair> GlobalPairs { get; set; } = [];
    public List<MirrorRule> GlobalMirrorRules { get; set; } = [];
    public List<FavoriteLink> FavoriteLinks { get; set; } = [];
}

public enum ServerBarDisplayMode
{
    Icon,
    Text,
    IconAndText
}

[Serializable]
public sealed class PluginCollection
{
    public string Name { get; set; } = "Новая коллекция";
    public string Description { get; set; } = "";
    // Kept only to migrate collections created by versions before unique plugin IDs.
    public List<string> PluginNames { get; set; } = [];
    public List<CollectionPlugin> Members { get; set; } = [];
    public List<CollectionRule> Rules { get; set; } = [];
    public List<PluginPair> Pairs { get; set; } = [];
    public List<MirrorRule> MirrorRules { get; set; } = [];
    public bool Expanded { get; set; } = false;
}

[Serializable]
public sealed class FavoriteLink
{
    public string Name { get; set; } = "";
    public List<string> PluginIds { get; set; } = [];
    public List<MirrorRule> Rules { get; set; } = [];
    public bool Expanded { get; set; }
}

[Serializable]
public sealed class MirrorRule
{
    public string TriggerPlugin { get; set; } = "";
    public List<string> DisableWhenEnabled { get; set; } = [];
    public List<string> EnableWhenEnabled { get; set; } = [];
}

[Serializable]
public sealed class PluginPair
{
    public string PluginA { get; set; } = "";
    public string PluginB { get; set; } = "";
}

[Serializable]
public sealed class CollectionPlugin
{
    /// <summary>Dalamud InternalName: this is unique even when display names are identical.</summary>
    public string InternalName { get; set; } = "";
    public bool DisableWithCollection { get; set; } = true;
}

/// <summary>Rule is deliberately stored on a collection, never globally.</summary>
[Serializable]
public sealed class CollectionRule
{
    public string TriggerPlugin { get; set; } = "";
    public bool TriggerEnabled { get; set; } = true;
    public string TargetPlugin { get; set; } = "";
    public bool TargetEnabled { get; set; }
}
