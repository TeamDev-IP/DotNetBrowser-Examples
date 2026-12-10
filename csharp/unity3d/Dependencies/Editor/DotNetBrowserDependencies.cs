#region Copyright

// Copyright © 2026, TeamDev. All rights reserved.
// 
// Redistribution and use in source and/or binary forms, with or without
// modification, must retain the above copyright notice and the following
// disclaimer.
// 
// THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS
// "AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT
// LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR
// A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT
// OWNER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL,
// SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT
// LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE,
// DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY
// THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
// (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
// OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.

#endregion

using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
///     Restores the DotNetBrowser assemblies when the project is loaded, after a script recompile,
///     and when the active build target changes.
/// </summary>
[InitializeOnLoad]
public class DotNetBrowserDependencies : IActiveBuildTargetChanged, IPreprocessBuildWithReport
{
    private static readonly string AssembliesPath = Path.Combine(Application.dataPath, "Assemblies");
    private static readonly string Version = "4.6.0";
    static DotNetBrowserDependencies()
    {
        // The restore refreshes the asset database, which shouldn't happen while the Editor is still
        // loading the project.
        EditorApplication.delayCall += RestoreAfterReload;
    }

    public int callbackOrder => 0;

    public void OnActiveBuildTargetChanged(BuildTarget previousTarget, BuildTarget newTarget)
    {
        DependencyResolver.WasCanceled = false;
        Restore();
    }

    // Stops a build that would ship without the Chromium binaries for its platform, or with old ones.
    public void OnPreprocessBuild(BuildReport report)
    {
        if (DependencyResolver.IsRestoring)
        {
            throw new BuildFailedException("The DotNetBrowser assemblies are being restored. "
                                           + "Wait until the restore finishes.");
        }

        List<string> missing = new DependencyResolver(Version, AssembliesPath)
            .MissingChromium(report.summary.platform);
        if (missing.Any())
        {
            throw new BuildFailedException("The Chromium binaries for this build target are missing or outdated: "
                                           + string.Join(", ", missing) + ". To download them, use the "
                                           + "\"DotNetBrowser → Restore DotNetBrowser Dependencies\" menu item, "
                                           + "and build again when the download finishes.");
        }
    }

    // A canceled restore can leave new assemblies in the project, and importing them reloads scripts.
    // So after a cancel, script reloads don't start a download until the Editor is opened again.
    private static void RestoreAfterReload()
    {
        if (!DependencyResolver.WasCanceled)
        {
            Restore();
        }
    }

    private static void Restore()
    {
        new DependencyResolver(Version, AssembliesPath).Restore();
    }

    [MenuItem("DotNetBrowser/Restore DotNetBrowser Dependencies", false, 1)]
    public static void RestoreDependencies()
    {
        DependencyResolver.WasCanceled = false;
        Restore();
    }
}
