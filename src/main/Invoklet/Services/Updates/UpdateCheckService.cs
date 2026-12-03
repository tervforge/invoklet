using System.Reflection;
using Invoklet.Services.Preferences;
using Invoklet.Services.Setup;

namespace Invoklet.Services.Updates;

/// <param name="informationalVersion">The running version with its pre-release suffix; read from this assembly when null.</param>
public sealed class UpdateCheckService(IPreferencesService preferences, IReleaseMetadataReader metadataReader,
    string? informationalVersion = null) : IUpdateCheckService
{
    private static readonly Uri LatestReleaseApi = new("https://api.github.com/repos/tervforge/invoklet/releases/latest");
    private static readonly TimeSpan Interval = TimeSpan.FromDays(1);
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    // A preview x.y.z-preview.N has the assembly version x.y.z.0, so the stable x.y.z release is an update for it.
    private readonly bool _runningPreview = (informationalVersion ?? typeof(UpdateCheckService).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "").Split('+')[0].Contains('-');

    public Task<UpdateCheckResult> CheckDailyAsync(Version currentVersion, DateTimeOffset now, CancellationToken ct)
    {
        if (preferences.Session.LastUpdateCheckUtc is { } last && now - last < Interval)
            return Task.FromResult(new UpdateCheckResult(false, null));

        preferences.Session.LastUpdateCheckUtc = now;
        try { preferences.Save(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }

        return CheckNowAsync(currentVersion, ct);
    }

    public async Task<UpdateCheckResult> CheckNowAsync(Version currentVersion, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(Timeout);
        string? tag;
        try { tag = await metadataReader.ReadStringAsync(LatestReleaseApi, "tag_name", timeout.Token); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return new(false, null); }

        if (tag is null || !Version.TryParse(tag.TrimStart('v', 'V'), out var latest)) return new(false, null);
        var comparison = WithoutRevision(latest).CompareTo(WithoutRevision(currentVersion));
        var available = comparison > 0 || comparison == 0 && _runningPreview
            ? new UpdateAvailable(latest, new Uri($"https://github.com/tervforge/invoklet/releases/tag/{Uri.EscapeDataString(tag)}"))
            : null;
        return new(true, available);
    }

    private static Version WithoutRevision(Version version) => new(version.Major, version.Minor, Math.Max(version.Build, 0));
}
