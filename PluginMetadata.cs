using Dalamud.Plugin;
using System;
using System.Runtime.CompilerServices;

namespace PluginCollectionsManager;

internal static class PluginMetadata
{
    private sealed record Values(string Repository, string Icon);
    private static readonly Values Empty = new("", "");
    // A manifest is immutable for one installed revision; a replacement gets a new cache key.
    private static readonly ConditionalWeakTable<object, Values> Cache = new();

    private static Values Read(object manifest)
    {
        try
        {
            var type = manifest.GetType();
            return new Values(
                type.GetProperty("InstalledFromUrl")?.GetValue(manifest) as string ?? "",
                type.GetProperty("IconUrl")?.GetValue(manifest) as string ?? "");
        }
        catch (Exception exception)
        {
            Plugin.Log.Warning(exception, "Could not read plugin manifest metadata");
            return Empty;
        }
    }

    private static Values For(IExposedPlugin plugin)
    {
        try
        {
            var manifest = plugin.Manifest;
            return manifest is null ? Empty : Cache.GetValue(manifest, Read);
        }
        catch (Exception exception)
        {
            Plugin.Log.Warning(exception, "Could not read metadata for {Plugin}", plugin.InternalName);
            return Empty;
        }
    }

    // InstalledFromUrl belongs to Dalamud's local manifest implementation, not RepoUrl.
    internal static string InstalledFrom(IExposedPlugin plugin) => For(plugin).Repository;
    internal static string IconUrl(IExposedPlugin plugin) => For(plugin).Icon;
}
