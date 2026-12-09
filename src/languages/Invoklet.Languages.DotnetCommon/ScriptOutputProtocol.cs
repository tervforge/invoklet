using System.Text;
using System.Text.Json;

namespace Invoklet.Languages.DotnetCommon;

/// <summary>A request of Util.ReadLine, GetSecret, SetSecret or GetPath, as a running script writes it on stdout.</summary>
internal readonly record struct ScriptInputRequest(
    string? Prompt, bool IsPassword, string? Secret, string? Value, bool Remove, bool Read, string? Path);

/// <summary>
/// The records a running script writes among its stdout lines: a Dump, a request for input, or that the script listens
/// for Stop. A record is recognized anywhere in a line, not only at its start: a script that wrote text without a line
/// break (Console.Write) before calling Dump/ReadLine leaves the record after that text. To keep arbitrary output from
/// being taken for a record, the sentinel must be followed by the rest of the line being a valid base64 payload (the
/// Stop marker: nothing at all).
/// </summary>
internal static class ScriptOutputProtocol
{
    // Record Separator + base64 — see Invoklet.Runtime.ObjectExtensions.DumpLinePrefixChar.
    public const char DumpPrefix = '\x1e';

    // ASCII Unit Separator + base64 JSON — see Invoklet.Runtime.Util.InputRequestPrefixChar.
    public const char InputRequestPrefix = '\x1f';

    // ASCII Group Separator — see Invoklet.Runtime.Util.CancelListeningPrefixChar: the script asked for
    // Util.CancellationToken, so Stop asks it to finish (RequestStop) before ending it.
    public const char CancelListeningPrefix = '\x1d';

    /// <summary>
    /// Where the record in <paramref name="line"/> starts. A request for input counts only when
    /// <paramref name="acceptsInput"/>: while a script Invoklet started, with a stdin of its own, runs.
    /// </summary>
    public static bool TryFindRecord(string line, bool acceptsInput, out int index)
    {
        for (int i = 0; i < line.Length; i++)
        {
            ReadOnlySpan<char> payload = line.AsSpan(i + 1);
            bool isRecord = line[i] switch
            {
                DumpPrefix => IsBase64Payload(payload),
                CancelListeningPrefix => payload.IsEmpty,
                InputRequestPrefix => acceptsInput && IsBase64Payload(payload),
                _ => false,
            };
            if (isRecord)
            {
                index = i;
                return true;
            }
        }
        index = -1;
        return false;
    }

    /// <summary>The request in a payload; an empty request when the payload is not one.</summary>
    public static ScriptInputRequest ParseInputRequest(string base64)
    {
        try
        {
            var json = Encoding.UTF8.GetString(Convert.FromBase64String(base64));
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            return new ScriptInputRequest(
                Prompt: Text(root, "Prompt"),
                IsPassword: Flag(root, "IsPassword"),
                Secret: Text(root, "Secret"),
                Value: Text(root, "Value"),
                Remove: Flag(root, "Remove"),
                Read: Flag(root, "Read"),
                Path: Text(root, "Path"));
        }
        catch (Exception)
        {
            return default;
        }

        static string? Text(JsonElement root, string name) =>
            root.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
        static bool Flag(JsonElement root, string name) =>
            root.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.True;
    }

    // The payload is trimmed as the consumers do (a stray CR or space must not hide a record).
    private static bool IsBase64Payload(ReadOnlySpan<char> payload)
    {
        payload = payload.Trim();
        return !payload.IsEmpty && Convert.TryFromBase64Chars(payload, new byte[payload.Length], out _);
    }
}
