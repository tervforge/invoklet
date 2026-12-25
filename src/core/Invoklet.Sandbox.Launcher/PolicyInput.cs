using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using Invoklet.Sandbox.Launching;

namespace Invoklet.Sandbox.Launcher;

/// <summary>
/// Reads the policy the host writes first on the launcher's standard input: its length in decimal digits, a newline,
/// then the JSON. It never lives in a file, so no other process of the user, a sandboxed one included, can read it or
/// swap it. The read takes exactly those bytes, one system call at a time and with no buffer, so whatever the host
/// writes after them is left in the pipe for the program.
/// </summary>
internal static partial class PolicyInput
{
    /// <summary>The longest policy the launcher accepts.</summary>
    public const int MaximumLength = 16 * 1024 * 1024;

    private const int Eintr = 4;

    public static LauncherPolicy Read()
    {
        var length = ReadLength();
        var bytes = new byte[length];
        ReadExactly(bytes);

        LauncherPolicy? policy;
        try
        {
            policy = JsonSerializer.Deserialize(bytes, LauncherPolicyJson.Default.LauncherPolicy);
        }
        catch (JsonException exception)
        {
            throw new LauncherException($"The policy is not valid: {exception.Message}");
        }
        if (policy is null)
            throw new LauncherException("The policy is empty.");
        if (policy.Version != LauncherPolicy.CurrentVersion)
        {
            throw new LauncherException(
                $"The policy has format version {policy.Version}; this launcher reads version {LauncherPolicy.CurrentVersion}.");
        }
        foreach (var item in policy.Read.Concat(policy.Write).Concat(policy.List).Concat(policy.Execute))
        {
            if (!Path.IsPathFullyQualified(item))
                throw new LauncherException($"The policy names a path that is not absolute: {item}");
        }
        foreach (var variable in policy.Environment)
        {
            if (variable.IndexOf('=', StringComparison.Ordinal) < 1 || variable.Contains('\0', StringComparison.Ordinal))
                throw new LauncherException($"The policy has an environment entry that is not NAME=value: {variable}");
        }
        return policy;
    }

    private static int ReadLength()
    {
        Span<byte> one = stackalloc byte[1];
        var digits = 0;
        long length = 0;
        while (true)
        {
            if (ReadSome(one) == 0)
                throw new LauncherException("The policy did not arrive on standard input.");
            if (one[0] == (byte)'\n' && digits > 0)
                break;
            if (one[0] is < (byte)'0' or > (byte)'9' || ++digits > 9)
                throw new LauncherException("The policy on standard input does not start with its length.");
            length = (length * 10) + (one[0] - '0');
        }
        if (length is 0 or > MaximumLength)
        {
            throw new LauncherException(string.Create(CultureInfo.InvariantCulture,
                $"The policy is {length} bytes long; the launcher takes 1 to {MaximumLength}."));
        }
        return (int)length;
    }

    private static void ReadExactly(Span<byte> buffer)
    {
        while (!buffer.IsEmpty)
        {
            var count = ReadSome(buffer);
            if (count == 0)
                throw new LauncherException("The policy on standard input ended early.");
            buffer = buffer[count..];
        }
    }

    private static unsafe int ReadSome(Span<byte> buffer)
    {
        fixed (byte* pointer = buffer)
        {
            while (true)
            {
                var count = ReadNative(0, pointer, (nuint)buffer.Length);
                if (count >= 0)
                    return (int)count;
                if (Marshal.GetLastPInvokeError() != Eintr)
                {
                    throw new LauncherException(
                        $"Could not read the policy from standard input: {Marshal.GetPInvokeErrorMessage(Marshal.GetLastPInvokeError())}");
                }
            }
        }
    }

    [LibraryImport("libc", EntryPoint = "read", SetLastError = true)]
    private static unsafe partial nint ReadNative(int descriptor, byte* buffer, nuint count);
}
