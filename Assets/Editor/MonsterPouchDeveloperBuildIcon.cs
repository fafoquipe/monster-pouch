using System;
using UnityEditor;

// Compatibility entry point retained for the existing Android build pipeline.
// Both variants now select explicit art and restore every icon slot afterward.
public sealed class MonsterPouchDeveloperBuildIcon : AssetPostprocessor
{
    public const string Source = MoELauncherIcons.DevLegacy;
    public const string Overlay = MoELauncherIcons.DevForeground;
    public static string Prepare() => MoELauncherIcons.Prepare();
    public static IDisposable UseForBuild(bool dedicatedDeveloperBuild) =>
        MoELauncherIcons.UseForBuild(dedicatedDeveloperBuild);
}
