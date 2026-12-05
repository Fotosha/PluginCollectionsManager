using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Plugin;
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace PluginCollectionsManager;

internal sealed class PluginIconCache : IDisposable
{
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(8) };
    private readonly Dictionary<string, Task<IDalamudTextureWrap?>> tasks = [];
    private readonly CancellationTokenSource stop = new();

    public IDalamudTextureWrap? Get(IExposedPlugin plugin)
    {
        var url = PluginMetadata.IconUrl(plugin);
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return null;
        if (!tasks.TryGetValue(url, out var task)) tasks[url] = task = Load(uri, stop.Token);
        return task.IsCompletedSuccessfully ? task.Result : null;
    }

    private static async Task<IDalamudTextureWrap?> Load(Uri uri, CancellationToken token)
    {
        try
        {
            using var response = await Client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength is > 2_000_000) return null;
            await using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            using var buffer = new MemoryStream();
            var chunk = new byte[32_768];
            int count;
            while ((count = await stream.ReadAsync(chunk, token).ConfigureAwait(false)) > 0)
            {
                if (buffer.Length + count > 2_000_000) return null;
                buffer.Write(chunk, 0, count);
            }
            return await Plugin.Textures.CreateFromImageAsync(buffer.ToArray()).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            if (!token.IsCancellationRequested) Plugin.Log.Warning(exception, "Plugin icon could not be loaded: {Url}", uri);
            return null;
        }
    }

    public void Dispose()
    {
        stop.Cancel();
        foreach (var task in tasks.Values)
        {
            if (task.IsCompletedSuccessfully) task.Result?.Dispose();
            else _ = task.ContinueWith(t => { if (t.IsCompletedSuccessfully) t.Result?.Dispose(); }, TaskScheduler.Default);
        }
        stop.Dispose();
    }
}
