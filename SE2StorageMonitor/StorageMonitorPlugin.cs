using Keen.VRage.Core;
using Keen.VRage.Core.Plugins;
using Keen.VRage.Library.Utils;
using SE2Core;
using System.Reflection;

namespace SE2StorageMonitor;

public sealed class StorageMonitorPlugin : IPlugin, IDisposable
{
    private static StorageMonitorPlugin? _instance;
    private readonly Timer _timer;
    private readonly StorageMonitorSettings _settings;
    private bool _installed;
    private int _tickQueued;
    private volatile bool _disposed;

    public StorageMonitorPlugin(PluginHost host)
    {
        Log.Init("StorageMonitor");
        Log.Write("Plugin loaded.");
        Log.Flush();
        Interlocked.Exchange(ref _instance, this);
        var pluginDirectory = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? AppContext.BaseDirectory;
        _settings = new StorageMonitorSettings(pluginDirectory);
        _timer = new Timer(_ => Pump(), null, TimeSpan.FromSeconds(1), Timeout.InfiniteTimeSpan);
    }

    internal static void RequestImmediateScan() =>
        Volatile.Read(ref _instance)?.QueueTick();

    private void Pump()
    {
        try
        {
            _settings.ReloadIfChanged();

            if (!_disposed && VRageCore.HasValue)
            {
                if (!_installed)
                {
                    _installed = true;
                    try { Feature.InstallAll(new HarmonyLib.Harmony("se2.StorageMonitor".ToLowerInvariant())); }
                    catch (Exception ex) { Log.Write($"Install failed: {ex}"); }
                }

                QueueTick();
            }
        }
        catch (Exception ex)
        {
            Log.Write($"Pump error: {ex}");
        }
        finally
        {
            if (!_disposed)
            {
                try { _timer.Change(_settings.ScanInterval, Timeout.InfiniteTimeSpan); }
                catch (ObjectDisposedException) { }
            }
            Log.Flush();
        }
    }

    private void QueueTick()
    {
        if (_disposed || !VRageCore.HasValue || Interlocked.CompareExchange(ref _tickQueued, 1, 0) != 0)
            return;

        try
        {
            Singleton<VRageCore>.Instance.UpdateQueue.Enqueue(() =>
            {
                Interlocked.Exchange(ref _tickQueued, 0);
                if (_disposed)
                    return;
                try
                {
                    Sessions.Refresh();
                    global::SE2StorageMonitor.Game.Hooks.Tick();
                }
                catch (Exception ex)
                {
                    Log.Write($"Storage scan failed: {ex}");
                }
                finally
                {
                    Log.Flush();
                }
            });
        }
        catch
        {
            Interlocked.Exchange(ref _tickQueued, 0);
            throw;
        }
    }

    public void Dispose()
    {
        _disposed = true;
        Interlocked.Exchange(ref _instance, null);
        _timer.Dispose();
        Log.Close();
    }
}
