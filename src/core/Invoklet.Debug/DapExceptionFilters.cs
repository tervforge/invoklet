using System.Text.Json;

namespace Invoklet.Debug;

/// <summary>The exception filters of a DAP session: which ones the adapter offers and which of them a run asks for.</summary>
internal static class DapExceptionFilters
{
    // Preference order for "break on uncaught exceptions": the standard DAP/vsdbg id, then netcoredbg's.
    private static readonly string[] UncaughtExceptionFilterIds = ["unhandled", "user-unhandled"];

    /// <summary>
    /// Maps Invoklet's two exception-breaking settings onto filter ids the adapter actually declared.
    /// "Uncaught" prefers the standard <c>unhandled</c> id and falls back to netcoredbg's
    /// <c>user-unhandled</c>; a setting with no declared counterpart is dropped with a warning
    /// rather than sent and rejected.
    /// </summary>
    public static List<string> Select(
        IReadOnlyCollection<string> declared, bool breakOnAll, bool breakOnUncaught, out string? warning)
    {
        warning = null;
        if (breakOnAll)
        {
            if (declared.Contains("all")) return ["all"];
            warning = "The debugger doesn't support breaking on all exceptions";
        }

        if (breakOnAll || breakOnUncaught)
        {
            foreach (var id in UncaughtExceptionFilterIds)
            {
                if (declared.Contains(id))
                {
                    if (warning is not null) warning += $"; breaking on '{id}' exceptions instead.";
                    return [id];
                }
            }

            warning = (warning ?? "The debugger doesn't support breaking on uncaught exceptions")
                + $"; exception breakpoints are disabled (declared filters: {(declared.Count > 0 ? string.Join(", ", declared) : "none")}).";
        }

        return [];
    }

    /// <summary>The exception filter ids an adapter declared in its <c>initialize</c> capabilities.</summary>
    public static IReadOnlyList<string> Declared(JsonElement capabilities)
    {
        if (capabilities.ValueKind != JsonValueKind.Object
            || !capabilities.TryGetProperty("exceptionBreakpointFilters", out var filtersEl)
            || filtersEl.ValueKind != JsonValueKind.Array)
            return [];

        return filtersEl.EnumerateArray()
            .Select(f => f.ValueKind == JsonValueKind.Object ? (f.TryGetProperty("filter", out var id) ? id.GetString() : null) : null)
            .OfType<string>()
            .ToList();
    }
}
