using System.Text.Json;

namespace Invoklet.Debug;

/// <summary>The exception filters of a DAP session: which ones the adapter offers and which of them a run asks for.</summary>
internal static class DapExceptionFilters
{
    /// <summary>
    /// Maps Invoklet's two exception-breaking settings onto filter ids the adapter actually declared.
    /// "Uncaught" asks for the standard <c>unhandled</c> id when declared and otherwise for nothing:
    /// netcoredbg declares no such id but stops on every exception that would end the process
    /// whatever the filters say. Its <c>user-unhandled</c> is not a stand-in: with Just My Code on
    /// (always, when it attaches) it also stops on an exception that leaves an <c>async</c> method,
    /// since the task the method returns catches it, even when the script catches it further up.
    /// "All" with no declared <c>all</c> falls back to "uncaught" with a warning.
    /// </summary>
    public static List<string> Select(
        IReadOnlyCollection<string> declared, bool breakOnAll, bool breakOnUncaught, out string? warning)
    {
        warning = null;
        if (breakOnAll)
        {
            if (declared.Contains("all")) return ["all"];
            warning = "The debugger doesn't support breaking on all exceptions; breaking on unhandled exceptions only.";
        }

        return (breakOnAll || breakOnUncaught) && declared.Contains("unhandled") ? ["unhandled"] : [];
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
