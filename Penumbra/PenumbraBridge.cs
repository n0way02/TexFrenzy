using System;
using System.Collections.Generic;
using System.IO;
using Dalamud.Plugin.Ipc;

namespace TexFrenzy.Penumbra;

/// <summary>
/// Safe wrapper over Penumbra IPC V5 (works even if Penumbra is not installed or unloaded).
/// </summary>
public sealed class PenumbraBridge
{
    private readonly ICallGateSubscriber<string> _getModDir;
    private readonly ICallGateSubscriber<Dictionary<string, string>> _getModList;
    private readonly ICallGateSubscriber<string, int> _addMod;
    private readonly ICallGateSubscriber<string, string, int> _reloadMod;
    private readonly ICallGateSubscriber<int, (bool, bool, (Guid, string))> _getCollectionForObject;
    private readonly ICallGateSubscriber<Guid, string, string, bool, int> _trySetMod;
    private readonly ICallGateSubscriber<Guid, string, string, int, int> _trySetModPriority;
    private readonly ICallGateSubscriber<int, int, object?> _redrawObject;
    private readonly ICallGateSubscriber<string, string> _resolvePlayerPath;
    private readonly ICallGateSubscriber<string, string> _resolveDefaultPath;

    public bool IsAvailable { get; private set; }
    public string LastError { get; private set; } = string.Empty;

    public PenumbraBridge()
    {
        var pi = Plugin.PluginInterface;
        _getModDir             = pi.GetIpcSubscriber<string>("Penumbra.GetModDirectory");
        _getModList            = pi.GetIpcSubscriber<Dictionary<string, string>>("Penumbra.GetModList");
        _addMod                = pi.GetIpcSubscriber<string, int>("Penumbra.AddMod.V5");
        _reloadMod             = pi.GetIpcSubscriber<string, string, int>("Penumbra.ReloadMod.V5");
        _getCollectionForObject = pi.GetIpcSubscriber<int, (bool, bool, (Guid, string))>("Penumbra.GetCollectionForObject.V5");
        _trySetMod             = pi.GetIpcSubscriber<Guid, string, string, bool, int>("Penumbra.TrySetMod.V5");
        _trySetModPriority     = pi.GetIpcSubscriber<Guid, string, string, int, int>("Penumbra.TrySetModPriority.V5");
        _redrawObject          = pi.GetIpcSubscriber<int, int, object?>("Penumbra.RedrawObject.V5");
        _resolvePlayerPath     = pi.GetIpcSubscriber<string, string>("Penumbra.ResolvePlayerPath");
        _resolveDefaultPath    = pi.GetIpcSubscriber<string, string>("Penumbra.ResolveDefaultPath");
        RefreshAvailability();
    }

    public void RefreshAvailability()
    {
        try
        {
            var dir = _getModDir.InvokeFunc();
            IsAvailable = !string.IsNullOrWhiteSpace(dir);
            LastError = string.Empty;
        }
        catch
        {
            IsAvailable = false;
        }
    }

    public string GetModDirectory()
    {
        try
        {
            var dir = _getModDir.InvokeFunc();
            if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
            {
                IsAvailable = true;
                return dir;
            }
        }
        catch
        {
            IsAvailable = false;
        }

        if (!string.IsNullOrWhiteSpace(Plugin.Config.ManualPenumbraDir) && Directory.Exists(Plugin.Config.ManualPenumbraDir))
            return Plugin.Config.ManualPenumbraDir;

        return string.Empty;
    }

    public Dictionary<string, string> GetModList()
    {
        try
        {
            var dict = _getModList.InvokeFunc();
            if (dict != null)
            {
                IsAvailable = true;
                return dict;
            }
        }
        catch
        {
            // Fallback: scan directory directly if manual dir is configured
        }

        var fallback = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var root = GetModDirectory();
        if (!string.IsNullOrWhiteSpace(root) && Directory.Exists(root))
        {
            foreach (var dir in Directory.GetDirectories(root))
            {
                var name = Path.GetFileName(dir);
                if (!string.IsNullOrWhiteSpace(name))
                    fallback[name] = name;
            }
        }
        return fallback;
    }

    public bool AddOrReloadMod(string modFolderName, string modDisplayName)
    {
        try
        {
            // Try AddMod first (succeeds for new mods), then ReloadMod (updates existing mods)
            try { _addMod.InvokeFunc(modFolderName); } catch { /* already exists */ }
            _reloadMod.InvokeFunc(modFolderName, modDisplayName);
            return true;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            Plugin.Log.Warning(ex, "Penumbra AddOrReloadMod failed.");
            return false;
        }
    }

    public bool EnableModForLocalPlayer(string modFolderName, string modDisplayName, int priority)
    {
        try
        {
            var (valid, _, col) = _getCollectionForObject.InvokeFunc(0);
            if (!valid || col.Item1 == Guid.Empty)
                return false;

            _trySetMod.InvokeFunc(col.Item1, modFolderName, modDisplayName, true);
            _trySetModPriority.InvokeFunc(col.Item1, modFolderName, modDisplayName, priority);
            return true;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            Plugin.Log.Warning(ex, "Penumbra EnableModForLocalPlayer failed.");
            return false;
        }
    }

    public bool DisableModForLocalPlayer(string modFolderName, string modDisplayName)
    {
        try
        {
            var (valid, _, col) = _getCollectionForObject.InvokeFunc(0);
            if (!valid || col.Item1 == Guid.Empty)
                return false;

            _trySetMod.InvokeFunc(col.Item1, modFolderName, modDisplayName, false);
            return true;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            Plugin.Log.Warning(ex, "Penumbra DisableModForLocalPlayer failed.");
            return false;
        }
    }

    public bool RedrawLocalPlayer()
    {
        try
        {
            _redrawObject.InvokeAction(0, 0); // 0 = local player, 0 = Redraw
            return true;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            Plugin.Log.Warning(ex, "Penumbra RedrawLocalPlayer failed.");
            return false;
        }
    }

    /// <summary>
    /// Resolves a game path (including custom Bibo+/Gen3/TBSE paths like chara/bibo_mid_base.tex)
    /// to the real modded file path on disk via Penumbra IPC!
    /// </summary>
    public string? ResolveActiveFileOnDisk(string gamePath)
    {
        try
        {
            var resolved = _resolvePlayerPath.InvokeFunc(gamePath);
            if (!string.IsNullOrWhiteSpace(resolved) && File.Exists(resolved))
                return resolved;
        }
        catch { /* try default collection */ }

        try
        {
            var resolved = _resolveDefaultPath.InvokeFunc(gamePath);
            if (!string.IsNullOrWhiteSpace(resolved) && File.Exists(resolved))
                return resolved;
        }
        catch { }

        return null;
    }
}
