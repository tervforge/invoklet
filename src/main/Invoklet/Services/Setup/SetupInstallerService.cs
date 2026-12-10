using System.Formats.Tar;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Invoklet.Services.Setup;

// First-run setup wizard's installer — fetches the .NET SDK and netcoredbg from their real, official
// sources (live report 2026-07-25: verified against the actual dotnet-install.sh/.ps1 scripts
// and the real Samsung/netcoredbg GitHub releases API, not guessed) instead of leaving the user to
// find and install both themselves before Invoklet's Run/Debug buttons do anything useful.
public sealed partial class SetupInstallerService(
    ISetupDownloader downloader,
    ISetupProcessRunner processRunner,
    IReleaseMetadataReader? metadataReader = null) : ISetupInstallerService
{
    private readonly IReleaseMetadataReader _metadataReader = metadataReader ?? new ReleaseMetadataReader(downloader);
    // InstallNetcoredbgAsync wipes and recreates this directory — tests pass their own temp directory
    // through the internal constructor so they never touch the user's real installation.
    private readonly string _netcoredbgInstallDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Invoklet", "netcoredbg");

    internal SetupInstallerService(
        ISetupDownloader downloader, ISetupProcessRunner processRunner, string netcoredbgInstallDir)
        : this(downloader, processRunner)
    {
        _netcoredbgInstallDir = netcoredbgInstallDir;
    }

    public async Task<SetupInstallPlan> PlanDotnetSdkAsync(CancellationToken ct)
    {
        var version = await _metadataReader.ReadStringAsync(new Uri(SetupConstants.DotnetReleaseMetadataUrl), "latest-sdk", ct);
        return new SetupInstallPlan(".NET SDK", version is not null && DotnetVersion().IsMatch(version) ? version : null,
            ResolveDotnetInstallDir(CurrentPlatform()), "Microsoft (dot.net)", ReplacesExisting: false);
    }

    public async Task<SetupInstallPlan> PlanNetcoredbgAsync(CancellationToken ct)
    {
        var tag = PinnedNetcoredbgTag(CurrentPlatform(), RuntimeInformation.OSArchitecture)
            ?? await _metadataReader.ReadStringAsync(new Uri(SetupConstants.NetcoredbgLatestReleaseApi), "tag_name", ct);
        return new SetupInstallPlan("netcoredbg", tag is not null && ReleaseTag().IsMatch(tag) ? tag : null,
            _netcoredbgInstallDir, "GitHub (Samsung/netcoredbg)", ReplacesExisting: Directory.Exists(_netcoredbgInstallDir));
    }

    // What a version or a tag from the network may look like before it goes into the installer's arguments or a download address.
    // Only a release: a preview listed as the channel's latest is not installed.
    [GeneratedRegex(@"^\d+\.\d+\.\d+$")]
    private static partial Regex DotnetVersion();

    [GeneratedRegex(@"^[0-9A-Za-z][0-9A-Za-z.\-]*$")]
    private static partial Regex ReleaseTag();

    public async Task<string> InstallDotnetSdkAsync(SetupInstallPlan plan, IProgress<SetupProgress> progress, CancellationToken ct)
    {
        var isWindows = OperatingSystem.IsWindows();
        var scriptUrl = isWindows
            ? new Uri(SetupConstants.DotnetInstallScriptUrlWindows)
            : new Uri(SetupConstants.DotnetInstallScriptUrlUnix);

        // A folder of its own, made for this user alone: a fixed name in the shared temp folder could be planted by another user of the machine
        // before bash or PowerShell runs what is in it.
        var work = Directory.CreateTempSubdirectory("Invoklet-setup-");
        try
        {
            return await InstallDotnetSdkAsync(plan, progress, isWindows, scriptUrl, Path.Combine(work.FullName, isWindows ? "dotnet-install.ps1" : "dotnet-install.sh"), ct);
        }
        finally
        {
            try { work.Delete(recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    private async Task<string> InstallDotnetSdkAsync(SetupInstallPlan plan, IProgress<SetupProgress> progress, bool isWindows, Uri scriptUrl, string scriptPath, CancellationToken ct)
    {
        const string downloadingScriptMessage = "Downloading the official .NET install script...";
        progress.Report(new SetupProgress(downloadingScriptMessage));
        var scriptDownloadPercent = new Progress<double>(percent =>
            progress.Report(new SetupProgress(downloadingScriptMessage, percent)));
        await downloader.DownloadFileAsync(scriptUrl, scriptPath, scriptDownloadPercent, ct);

        string exe;
        List<string> args;
        if (isWindows)
        {
            exe = "powershell";
            args = ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", scriptPath, "-InstallDir", plan.Folder,
                .. plan.Version is { } version ? new[] { "-Version", version } : ["-Channel", SetupConstants.DotnetChannel, "-Quality", "GA"]];
        }
        else
        {
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(scriptPath,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            exe = "bash";
            // What the plan showed: its version (the latest when it is unknown) in its folder.
            args = [scriptPath, "--install-dir", plan.Folder,
                .. plan.Version is { } version ? new[] { "--version", version } : ["--channel", SetupConstants.DotnetChannel, "--quality", "GA"]];
        }

        // dotnet-install itself gives no machine-readable percentage on stdout — its lines just become
        // the wizard's status text, with the progress bar left indeterminate for this step.
        progress.Report(new SetupProgress("Running the .NET SDK installer (this can take a few minutes)..."));
        var installerOutput = new Progress<string>(line => progress.Report(new SetupProgress(line)));
        var exitCode = await processRunner.RunAsync(exe, args, installerOutput, ct);
        if (exitCode != 0)
            throw new InvalidOperationException($"dotnet-install exited with code {exitCode}.");

        var installDir = plan.Folder;
        var dotnetExe = Path.Combine(installDir, isWindows ? "dotnet.exe" : "dotnet");

        if (!File.Exists(dotnetExe))
            throw new InvalidOperationException($"dotnet-install finished but {dotnetExe} wasn't found.");

        // dotnet-install runs as a separate child process — any PATH update it makes doesn't
        // propagate back to us. Prepend the install dir to OUR OWN process's PATH so
        // DotnetSdkProvider (`dotnet --list-sdks`) finds it immediately, without an app restart.
        var pathVar = Environment.GetEnvironmentVariable("PATH") ?? "";
        Environment.SetEnvironmentVariable("PATH", installDir + Path.PathSeparator + pathVar);

        return dotnetExe;
    }

    public async Task<string> InstallNetcoredbgAsync(SetupInstallPlan plan, IProgress<SetupProgress> progress, CancellationToken ct)
    {
        var (assetName, latestUrl) = ResolveNetcoredbgAsset();
        // The release the plan showed; the latest when it is unknown.
        var downloadUrl = plan.Version is { } tag ? new Uri($"{SetupConstants.NetcoredbgReleasesBase}/{tag}/{assetName}") : latestUrl;

        var work = Directory.CreateTempSubdirectory("Invoklet-setup-");
        try
        {
            return await InstallNetcoredbgAsync(progress, assetName, downloadUrl, Path.Combine(work.FullName, assetName), ct);
        }
        finally
        {
            try { work.Delete(recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    private async Task<string> InstallNetcoredbgAsync(IProgress<SetupProgress> progress, string assetName, Uri downloadUrl, string archivePath, CancellationToken ct)
    {
        var downloadingMessage = $"Downloading {assetName}...";
        progress.Report(new SetupProgress(downloadingMessage));
        var downloadPercent = new Progress<double>(percent =>
            progress.Report(new SetupProgress(downloadingMessage, percent)));
        await downloader.DownloadFileAsync(downloadUrl, archivePath, downloadPercent, ct);

        // Each validated archive gets its own directory. Settings switch to it only after a successful install.
        var installDir = _netcoredbgInstallDir;
        var stagingDir = installDir + $".{Guid.NewGuid():N}.new";
        Directory.CreateDirectory(stagingDir);
        try
        {
            progress.Report(new SetupProgress("Extracting..."));
            await using var archive = File.OpenRead(archivePath);
            var digest = Convert.ToHexString(await SHA256.HashDataAsync(archive, ct));
            archive.Position = 0;
            if (assetName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                ZipFile.ExtractToDirectory(archive, stagingDir);
            else
            {
                await using var gzipStream = new GZipStream(archive, CompressionMode.Decompress, leaveOpen: true);
                await TarFile.ExtractToDirectoryAsync(gzipStream, stagingDir, overwriteFiles: false, ct);
            }

            var exeName = OperatingSystem.IsWindows() ? "netcoredbg.exe" : "netcoredbg";
            var stagedExe = Directory.EnumerateFiles(stagingDir, exeName, SearchOption.AllDirectories).FirstOrDefault()
                ?? throw new InvalidOperationException($"netcoredbg archive extracted but no {exeName} was found in it.");
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(stagedExe,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                    | UnixFileMode.GroupRead | UnixFileMode.GroupExecute
                    | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);

            ct.ThrowIfCancellationRequested();
            var destination = Path.Combine(installDir, "versions", digest);
            var exePath = Path.Combine(destination, Path.GetRelativePath(stagingDir, stagedExe));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            try
            {
                Directory.Move(stagingDir, destination);
            }
            catch (IOException) when (File.Exists(exePath))
            {
                // Another install already published this exact archive.
            }

            progress.Report(new SetupProgress("Extracting done"));
            return exePath;
        }
        finally
        {
            try { Directory.Delete(stagingDir, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    // dotnet-install's own default install location when -InstallDir isn't passed (verified against
    // the real scripts, not documentation) — Windows: %LocalAppData%\Microsoft\dotnet; Linux/macOS:
    // $HOME/.dotnet. Both are per-user; neither needs admin/sudo. Platform taken as a parameter for
    // the same reason as ResolveNetcoredbgAsset — testable regardless of which OS runs the test.
    internal static string ResolveDotnetInstallDir(SetupOSPlatform platform) => platform switch
    {
        SetupOSPlatform.Windows => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "dotnet"),
        _ => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dotnet"),
    };

    // The release a platform has to keep, as the latest one dropped its build; null when it takes the latest.
    internal static string? PinnedNetcoredbgTag(SetupOSPlatform platform, Architecture arch) =>
        platform == SetupOSPlatform.MacOS && arch != Architecture.Arm64 ? SetupConstants.NetcoredbgIntelMacPinnedTag : null;

    private static (string AssetName, Uri Url) ResolveNetcoredbgAsset() =>
        ResolveNetcoredbgAsset(CurrentPlatform(), RuntimeInformation.OSArchitecture);

    private static SetupOSPlatform CurrentPlatform() =>
        OperatingSystem.IsWindows() ? SetupOSPlatform.Windows :
        OperatingSystem.IsMacOS() ? SetupOSPlatform.MacOS : SetupOSPlatform.Linux;

    // OS/arch taken as parameters (rather than read directly via OperatingSystem.Is*()/
    // RuntimeInformation.OSArchitecture inside this method) purely so this mapping can be unit
    // tested for every platform/arch branch regardless of which OS the test suite itself runs on.
    internal static (string AssetName, Uri Url) ResolveNetcoredbgAsset(SetupOSPlatform platform, Architecture arch)
    {
        switch (platform)
        {
            case SetupOSPlatform.Windows:
                return Asset("netcoredbg-win64.zip", latest: true);
            case SetupOSPlatform.MacOS:
                return arch == Architecture.Arm64
                    ? Asset("netcoredbg-osx-arm64.zip", latest: true)
                    : Asset("netcoredbg-osx-amd64.tar.gz", latest: false);
            default: // Linux — the only other platform Invoklet ships for.
                return arch == Architecture.Arm64
                    ? Asset("netcoredbg-linux-arm64.tar.gz", latest: true)
                    : Asset("netcoredbg-linux-amd64.tar.gz", latest: true);
        }

        static (string, Uri) Asset(string name, bool latest)
        {
            var url = latest
                ? $"{SetupConstants.NetcoredbgLatestBase}/{name}"
                : $"{SetupConstants.NetcoredbgReleasesBase}/{SetupConstants.NetcoredbgIntelMacPinnedTag}/{name}";
            return (name, new Uri(url));
        }
    }
}

public enum SetupOSPlatform { Windows, MacOS, Linux }
