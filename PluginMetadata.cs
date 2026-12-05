using Dalamud.Plugin;
using System;

namespace PluginCollectionsManager;

internal static class PluginMetadata
{
    // InstalledFromUrl belongs to Dalamud's local manifest implementation, not RepoUrl.
    internal static string InstalledFrom(IExposedPlugin plugin)
    {
        try
        {
            var manifest = plugin.Manifest;
            return manifest?.GetType().GetProperty("InstalledFromUrl")?.GetValue(manifest) as string ?? "";
        }
        catch (Exception exception)
        {
            Plugin.Log.Warning(exception, "Could not read installed repository for {Plugin}", plugin.InternalName);
            return "";
        }
    }

    internal static string IconUrl(IExposedPlugin plugin)
    {
        try
        {
            var manifest = plugin.Manifest;
            return manifest?.GetType().GetProperty("IconUrl")?.GetValue(manifest) as string ?? "";
        }
        catch { return ""; }
    }
}
