using System;
using Dalamud.Configuration;

namespace TexFrenzy;

[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    /// <summary>UI language: "en" or "pt" (defaults to English).</summary>
    public string Language { get; set; } = "en";

    /// <summary>Penumbra output mod folder name created/updated when applying live.</summary>
    public string OutputModName { get; set; } = "TexFrenzy Output";

    /// <summary>Optional manual override if Penumbra IPC directory is unavailable.</summary>
    public string ManualPenumbraDir { get; set; } = string.Empty;

    /// <summary>Working preview resolution (512, 1024, or 2048).</summary>
    public int PreviewResolution { get; set; } = 1024;

    /// <summary>Export resolution when applying/exporting (0 = match base layer, or 1024/2048/4096).</summary>
    public int ExportResolution { get; set; } = 2048;

    /// <summary>Automatically redraw local player via Penumbra after applying.</summary>
    public bool AutoRedrawOnApply { get; set; } = true;

    /// <summary>Priority assigned to the TexFrenzy output mod in Penumbra.</summary>
    public int OutputModPriority { get; set; } = 100;

    /// <summary>Show checkerboard transparency grid behind canvas.</summary>
    public bool ShowCheckerboard { get; set; } = true;

    /// <summary>Last directory opened in file dialogs.</summary>
    public string LastDirectory { get; set; } = string.Empty;

    /// <summary>Whether the interactive spotlight tutorial has been completed.</summary>
    public bool TutorialCompleted { get; set; } = false;

    /// <summary>Automatically show Update Notes when a new version is installed.</summary>
    public bool AutoShowChangelogOnUpdate { get; set; } = true;

    /// <summary>Last TexFrenzy version whose changelog was viewed.</summary>
    public string LastSeenChangelogVersion { get; set; } = string.Empty;

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
