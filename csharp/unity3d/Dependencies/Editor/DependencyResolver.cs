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

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using UnityEditor;
using Debug = UnityEngine.Debug;

/// <summary>
///     Downloads the DotNetBrowser assemblies from nuget.org: DotNetBrowser itself, its dependencies,
///     and the Chromium binaries for the Editor platform and the active build target.
/// </summary>
internal class DependencyResolver
{
    private const string PackageUriTemplate = "https://api.nuget.org/v3-flatcontainer/{0}/{1}/{0}.{1}.nupkg";
    private const string ProgressTitle = "Restoring DotNetBrowser dependencies";
    private const string MainPackage = "DotNetBrowser";
    private const string ProtobufPackage = "Google.Protobuf";
    private const string UnsafePackage = "System.Runtime.CompilerServices.Unsafe";
    private const string ChromiumPackagePrefix = "DotNetBrowser.Chromium.";
    private const string RetryHint =
        "To try again, use the \"DotNetBrowser → Restore DotNetBrowser Dependencies\" menu item.";
    private const string CanceledKey = "DotNetBrowserDependencies.RestoreCanceled";

    private static readonly string[] MainAssemblies =
    {
        "DotNetBrowser.dll",
        "DotNetBrowser.Core.dll",
        "DotNetBrowser.Logging.dll"
    };

    // A Chromium package is about 200 MB, so the request as a whole has no timeout. A connection that
    // sends nothing for this long fails the download instead of keeping script reloads locked.
    private static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(60);
    private static readonly HttpClient Client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
    private static bool isRestoring;

    private readonly string targetLocation;
    private readonly string tempLocation;
    private readonly string version;

    public DependencyResolver(string version, string targetLocation)
    {
        this.version = version;
        this.targetLocation = targetLocation;
        tempLocation = Path.GetFullPath(Path.Combine("Temp", "DotNetBrowserDependencies"));
    }

    /// <summary>
    ///     Indicates whether a restore is in progress.
    /// </summary>
    public static bool IsRestoring => isRestoring;

    /// <summary>
    ///     Indicates whether the user canceled the last restore. The value lives until the Editor closes,
    ///     so it outlasts the script reload that follows a canceled restore.
    /// </summary>
    public static bool WasCanceled
    {
        get => SessionState.GetBool(CanceledKey, false);
        set => SessionState.SetBool(CanceledKey, value);
    }

    /// <summary>
    ///     Downloads the missing or outdated assemblies in the background. The Editor shows the progress
    ///     in its status bar, and the download can be canceled in the Background Tasks window.
    /// </summary>
    public async void Restore()
    {
        if (isRestoring)
        {
            Log("The DotNetBrowser assemblies are already being restored.");
            return;
        }

        // The main assemblies are extracted after Google.Protobuf and Unsafe. If a restore stops before
        // that, the main assemblies stay missing or outdated, and the next restore downloads all of them again.
        bool mainMissing = MainAssemblies.Any(a => !IsCurrent(a))
                           || new[] { ProtobufPackage, UnsafePackage }
                              .Any(p => !File.Exists(Path.Combine(targetLocation, p + ".dll")));
        List<string> chromiumMissing = RequiredPlatforms()
                                       .Where(p => !IsCurrent(ChromiumPackagePrefix + p + ".dll")).ToList();

        if (!mainMissing && !chromiumMissing.Any())
        {
            Log("All DotNetBrowser assemblies are up to date.");
            return;
        }

        List<string> parts = new List<string>();
        if (mainMissing)
        {
            parts.Add($"DotNetBrowser {version} with its dependencies");
        }

        if (chromiumMissing.Any())
        {
            parts.Add("the Chromium binaries for " + string.Join(", ", chromiumMissing));
        }

        Log("Downloading " + string.Join(" and ", parts) + ".");

        int progressId = Progress.Start(ProgressTitle);
        CancellationTokenSource cancellation = new CancellationTokenSource();
        Progress.RegisterCancelCallback(progressId, () =>
        {
            cancellation.Cancel();
            return true;
        });
        isRestoring = true;
        // A script reload would stop the download, so reloads wait until it finishes.
        EditorApplication.LockReloadAssemblies();
        try
        {
            await Task.Run(() => DownloadAsync(mainMissing, chromiumMissing, progressId, cancellation.Token));
            Progress.Finish(progressId);
            Log("The DotNetBrowser assemblies are restored.");
        }
        // Mono reports a canceled request as a WebException, not as an OperationCanceledException.
        catch (Exception) when (cancellation.IsCancellationRequested)
        {
            WasCanceled = true;
            Progress.Finish(progressId, Progress.Status.Canceled);
            Debug.LogWarning("Restoring the DotNetBrowser assemblies was canceled. " + RetryHint);
        }
        catch (Exception e)
        {
            Progress.Finish(progressId, Progress.Status.Failed);
            Debug.LogError("Failed to restore the DotNetBrowser assemblies. " + RetryHint + "\n" + e);
        }
        finally
        {
            isRestoring = false;
            // Unlock first, so nothing below can keep script reloads locked.
            EditorApplication.UnlockReloadAssemblies();
            cancellation.Dispose();
            DeleteTempFiles();
            AssetDatabase.Refresh();
        }
    }

    /// <summary>
    ///     Gets the Chromium platforms that the Editor and the active build target need,
    ///     for example, "Win-x64" or "macOS-arm64".
    /// </summary>
    public static List<string> RequiredPlatforms()
    {
        List<string> platforms = new List<string> { EditorPlatform() };
        platforms.AddRange(TargetPlatforms(EditorUserBuildSettings.activeBuildTarget));
        return platforms.Distinct().ToList();
    }

    /// <summary>
    ///     Gets the Chromium assemblies of the given build target that are missing or have another version.
    /// </summary>
    public List<string> MissingChromium(BuildTarget target)
    {
        return TargetPlatforms(target).Select(p => ChromiumPackagePrefix + p + ".dll")
                                      .Where(a => !IsCurrent(a)).ToList();
    }

    /// <summary>
    ///     Gets the Chromium platforms that a player for the given build target needs.
    /// </summary>
    public static IEnumerable<string> TargetPlatforms(BuildTarget target)
    {
        switch (target)
        {
            case BuildTarget.StandaloneWindows:
                return new[] { "Win-x86" };
            case BuildTarget.StandaloneWindows64:
                return new[] { BuildArchitecture("Windows") == "ARM64" ? "Win-arm64" : "Win-x64" };
            case BuildTarget.StandaloneLinux64:
                return new[] { BuildArchitecture("Linux") == "ARM64" ? "Linux-arm64" : "Linux-x64" };
            case BuildTarget.StandaloneOSX:
                switch (BuildArchitecture("OSX"))
                {
                    case "x64":
                        return new[] { "macOS-x64" };
                    case "ARM64":
                        return new[] { "macOS-arm64" };
                    default:
                        return new[] { "macOS-x64", "macOS-arm64" };
                }
            default:
                return Array.Empty<string>();
        }
    }

    private static string EditorPlatform()
    {
        string architecture = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "arm64" : "x64";
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            return "Win-" + architecture;
        }

        return RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? "macOS-" + architecture : "Linux-" + architecture;
    }

    // The architecture setting of a standalone player is available only when the platform's
    // build support module is installed, so it's read through reflection. Returns null if the
    // module isn't installed.
    private static string BuildArchitecture(string platform)
    {
        string typeName = $"UnityEditor.{platform}Standalone.UserBuildSettings";
        Type settings = AppDomain.CurrentDomain.GetAssemblies()
                                 .Select(a => a.GetType(typeName))
                                 .FirstOrDefault(t => t != null);
        PropertyInfo architecture = settings?.GetProperty("architecture", BindingFlags.Public | BindingFlags.Static);
        return architecture?.GetValue(null)?.ToString();
    }

    private bool IsCurrent(string assembly)
    {
        string path = Path.Combine(targetLocation, assembly);
        if (!File.Exists(path))
        {
            return false;
        }

        try
        {
            // Compares the first three parts with the 4.6.0.x assembly version. A two-part "4.6" matches
            // installed assemblies too, but nuget.org serves the package only under the full "4.6.0".
            Version current = AssemblyName.GetAssemblyName(path).Version;
            Version pinned = new Version(version.Split('-')[0]);
            return current.Major == pinned.Major && current.Minor == pinned.Minor
                   && current.Build == Math.Max(pinned.Build, 0);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private async Task DownloadAsync(bool main, List<string> chromiumPlatforms, int progressId,
                                     CancellationToken cancellation)
    {
        Directory.CreateDirectory(tempLocation);
        Directory.CreateDirectory(targetLocation);
        List<string> packages = chromiumPlatforms.Select(p => ChromiumPackagePrefix + p).ToList();
        if (main)
        {
            packages.Insert(0, MainPackage);
        }

        for (int i = 0; i < packages.Count; i++)
        {
            string package = packages[i];
            string packageFile = await DownloadPackageAsync(package, version, progressId, i, packages.Count,
                                                            cancellation);
            using (ZipArchive archive = ZipFile.OpenRead(packageFile))
            {
                if (package == MainPackage)
                {
                    string protobufVersion = DependencyVersion(archive, package, ProtobufPackage)
                                             ?? throw new InvalidDataException(
                                                 $"The .nuspec file of {package} doesn't list {ProtobufPackage}.");
                    await DownloadDependencyAsync(ProtobufPackage, protobufVersion, progressId, i, packages.Count,
                                                  cancellation);
                    Extract(archive, package, MainAssemblies);
                }
                else
                {
                    Extract(archive, package, new[] { package + ".dll" });
                }
            }

            File.Delete(packageFile);
        }
    }

    // Downloads a package that another package depends on, and then its own dependency.
    private async Task DownloadDependencyAsync(string package, string packageVersion, int progressId,
                                               int index, int count, CancellationToken cancellation)
    {
        string packageFile = await DownloadPackageAsync(package, packageVersion, progressId, index, count,
                                                        cancellation);
        using (ZipArchive archive = ZipFile.OpenRead(packageFile))
        {
            string unsafeVersion = null;
            if (package == ProtobufPackage)
            {
                // Google.Protobuf needs System.Runtime.CompilerServices.Unsafe, which Unity doesn't provide.
                unsafeVersion = DependencyVersion(archive, package, UnsafePackage)
                                ?? throw new InvalidDataException(
                                    $"The .nuspec file of {package} doesn't list {UnsafePackage}.");
            }

            Extract(archive, package, new[] { package + ".dll" });
            if (unsafeVersion != null)
            {
                await DownloadDependencyAsync(UnsafePackage, unsafeVersion, progressId, index, count, cancellation);
            }
        }

        File.Delete(packageFile);
    }

    private async Task<string> DownloadPackageAsync(string package, string packageVersion, int progressId,
                                                    int index, int count, CancellationToken cancellation)
    {
        string id = package.ToLowerInvariant();
        Uri uri = new Uri(string.Format(PackageUriTemplate, id, packageVersion.ToLowerInvariant()));
        string packageFile = Path.Combine(tempLocation, $"{id}.{packageVersion}.nupkg");
        string description = $"Downloading {package} {packageVersion}";
        Log(description + "...");

        using (CancellationTokenSource idle = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
        {
            idle.CancelAfter(IdleTimeout);
            try
            {
                using (HttpResponseMessage response =
                       await Client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, idle.Token))
                {
                    if (!response.IsSuccessStatusCode)
                    {
                        throw new HttpRequestException(
                            $"{uri} returned {(int)response.StatusCode} {response.ReasonPhrase}.");
                    }

                    long? length = response.Content.Headers.ContentLength;
                    using (Stream source = await response.Content.ReadAsStreamAsync())
                    using (FileStream target = new FileStream(packageFile, FileMode.Create, FileAccess.Write))
                    {
                        byte[] buffer = new byte[1 << 20];
                        long received = 0;
                        int read;
                        while ((read = await source.ReadAsync(buffer, 0, buffer.Length, idle.Token)) > 0)
                        {
                            idle.CancelAfter(IdleTimeout);
                            await target.WriteAsync(buffer, 0, read, idle.Token);
                            received += read;
                            float packageProgress = length > 0 ? (float)received / length.Value : 0;
                            string size = length > 0
                                ? $"{received >> 20} of {length.Value >> 20} MB"
                                : $"{received >> 20} MB";
                            Progress.Report(progressId, (index + packageProgress) / count, $"{description}: {size}");
                        }

                        if (length > 0 && received != length.Value)
                        {
                            throw new IOException($"The download of {package} {packageVersion} was interrupted.");
                        }
                    }
                }
            }
            catch (Exception e) when (idle.IsCancellationRequested && !cancellation.IsCancellationRequested)
            {
                throw new TimeoutException($"{uri} sent no data for {IdleTimeout.TotalSeconds:0} seconds.", e);
            }
        }

        return packageFile;
    }

    // Extracts each file under a .tmp name, which Unity doesn't import, and copies it over the assembly
    // only when it's complete. So a failed or canceled download doesn't leave a partial assembly.
    private void Extract(ZipArchive archive, string package, IEnumerable<string> assemblies)
    {
        foreach (string assembly in assemblies)
        {
            // Matches lib/netstandard2.0 and runtimes/<platform>/lib/netstandard2.0, but not ref/netstandard2.0.
            ZipArchiveEntry entry =
                archive.Entries.FirstOrDefault(e => e.FullName.EndsWith("lib/netstandard2.0/" + assembly,
                                                                        StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidDataException($"{package} has no {assembly} for .NET Standard 2.0.");

            string destination = Path.Combine(targetLocation, assembly);
            string tempFile = destination + ".tmp";
            try
            {
                entry.ExtractToFile(tempFile, true);
                File.Copy(tempFile, destination, true);
            }
            finally
            {
                File.Delete(tempFile);
            }
        }
    }

    // Reads the version of a dependency from the package's .nuspec file. Returns null if it isn't listed.
    private static string DependencyVersion(ZipArchive archive, string package, string dependency)
    {
        ZipArchiveEntry nuspec = archive.Entries.First(e => e.FullName.EndsWith(".nuspec"));
        using (Stream stream = nuspec.Open())
        {
            XElement element = XDocument.Load(stream).Descendants()
                                        .Where(e => e.Name.LocalName == "group"
                                                    && ((string)e.Attribute("targetFramework") ?? "")
                                                       .TrimStart('.')
                                                       .Equals("NETStandard2.0",
                                                               StringComparison.OrdinalIgnoreCase))
                                        .Elements()
                                        .FirstOrDefault(e => (string)e.Attribute("id") == dependency);
            string range = (string)element?.Attribute("version");
            if (range == null)
            {
                return null;
            }

            // A NuGet version range such as "[4.5.2, )" starts with the lowest version.
            string lowest = range.Trim('[', ']', '(', ')', ' ').Split(',')[0].Trim();
            if (!Regex.IsMatch(lowest, @"^\d+(\.\d+){1,3}(-[0-9A-Za-z.\-]+)?$"))
            {
                throw new InvalidDataException($"The .nuspec file of {package} has an unexpected version "
                                               + $"of {dependency}: \"{range}\".");
            }

            return lowest;
        }
    }

    private void DeleteTempFiles()
    {
        try
        {
            if (Directory.Exists(tempLocation))
            {
                Directory.Delete(tempLocation, true);
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning($"Failed to delete {tempLocation}: {e.Message}");
        }
    }

    private static void Log(string message)
    {
        Debug.Log(message);
    }
}
