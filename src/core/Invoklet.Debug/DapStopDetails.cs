using Invoklet.Contracts.Models;
using Invoklet.Debug.Protocol;

namespace Invoklet.Debug;

/// <summary>What a DAP <c>stopped</c> event and its exception details mean for a debug run.</summary>
internal static class DapStopDetails
{
    /// <summary>The reason of a <c>stopped</c> event; null for one Invoklet does not stop for.</summary>
    public static DebugStopReason? ToStopReason(string? reason) => reason switch
    {
        "breakpoint" => DebugStopReason.Breakpoint,
        "step" => DebugStopReason.Step,
        "pause" => DebugStopReason.Pause,
        "exception" => DebugStopReason.Exception,
        "entry" => DebugStopReason.Entry,
        _ => null,
    };

    /// <summary>An <c>exceptionInfo</c> answer; <paramref name="fallbackType"/> when it names no type.</summary>
    public static DebugExceptionInfo ToExceptionInfo(ExceptionInfoResponseBody info, string? stopText, string? fallbackType)
    {
        var details = info.details;
        return new DebugExceptionInfo(
            TypeName: NullIfEmpty(details?.fullTypeName) ?? NullIfEmpty(details?.typeName) ?? NullIfEmpty(info.exceptionId) ?? fallbackType,
            Message: NullIfEmpty(details?.message) ?? NullIfEmpty(info.description),
            Description: stopText,
            StackTrace: NullIfEmpty(details?.stackTrace),
            IsUnhandled: info.breakMode is "unhandled" or "userUnhandled",
            InnerException: ToInnerException(details?.innerException, depth: 0));
    }

    // Only the first inner exception per level, and only a few levels: enough to explain the stop.
    private static DebugExceptionInfo? ToInnerException(List<ExceptionDetails>? inner, int depth)
    {
        if (depth >= 8 || inner is not [var d, ..]) return null;
        return new DebugExceptionInfo(
            NullIfEmpty(d.fullTypeName) ?? NullIfEmpty(d.typeName),
            NullIfEmpty(d.message),
            Description: null,
            NullIfEmpty(d.stackTrace),
            IsUnhandled: false,
            ToInnerException(d.innerException, depth + 1));
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
