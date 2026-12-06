using Invoklet.Languages.DotnetCommon;

namespace Invoklet.Services;

/// <summary>
/// The assembly explorer's search over its loaded assemblies: one index per assembly, built off the calling thread on first
/// use and kept until the assembly leaves. A build that fails is dropped, so the next search tries it again.
/// </summary>
internal sealed class AssemblySearchIndex(Func<IAssemblyBrowser> browser)
{
    private readonly Dictionary<string, Task<IReadOnlyList<AssemblySearchEntry>>> _indexes =
        new(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

    /// <summary>Searches every given assembly, building the indexes that are missing in parallel.</summary>
    /// <exception cref="OperationCanceledException">The search was cancelled while filtering.</exception>
    /// <remarks>Any other failure (an index that could not be built) is rethrown after that index is dropped.</remarks>
    public async Task<IReadOnlyList<AssemblySearchEntry>> SearchAsync(
        IReadOnlyList<string> assemblyPaths, string query, int limit, CancellationToken cancellationToken)
    {
        var builds = assemblyPaths.Select(path =>
        {
            if (!_indexes.TryGetValue(path, out var task))
            {
                var current = browser();
                task = Task.Run(() => current.BuildSearchIndex(path));
                _indexes[path] = task;
            }
            return (Path: path, Task: task);
        }).ToList();

        try
        {
            var indexes = await Task.WhenAll(builds.Select(b => b.Task));
            return await Task.Run(
                () => CSharpDecompilerService.Search(indexes.SelectMany(i => i).ToList(), query, limit),
                cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            foreach (var (path, task) in builds.Where(b => b.Task.IsFaulted))
            {
                if (_indexes.TryGetValue(path, out var current) && current == task)
                    _indexes.Remove(path);
            }
            throw;
        }
    }

    /// <summary>Drops the indexes of assemblies that are no longer loaded.</summary>
    public void Retain(Func<string, bool> isLoaded)
    {
        foreach (var path in _indexes.Keys.Where(p => !isLoaded(p)).ToList())
            _indexes.Remove(path);
    }

    /// <summary>The status line under a result list; past <paramref name="limit"/> only the first ones are shown.</summary>
    public static string DescribeCount(int count, int limit = int.MaxValue) => count switch
    {
        0 => "No results",
        1 => "1 result",
        _ when count > limit => $"First {limit} results",
        _ => $"{count} results",
    };
}
