using System.Text;
using Invoklet.Contracts.Models;

namespace Invoklet.Debug;

/// <summary>
/// The debuggee's output as whole lines. netcoredbg splits long stdout lines across several DAP output events, so each
/// category is buffered and only complete <c>\n</c>-terminated lines are passed on; <see cref="Flush"/> passes on the rest.
/// </summary>
internal sealed class DapOutputLines(OutputReceivedHandler? emit)
{
    private readonly StringBuilder _stdout = new();
    private readonly StringBuilder _stderr = new();

    /// <param name="category">The DAP output category; anything but <c>stderr</c> is standard output.</param>
    public void Append(string text, string category)
    {
        var kind = category == "stderr" ? OutputKind.StandardError : OutputKind.StandardOutput;
        var buf = category == "stderr" ? _stderr : _stdout;

        buf.Append(text);

        var content = buf.ToString();
        var start = 0;
        for (int i = 0; i < content.Length; i++)
        {
            if (content[i] != '\n') continue;
            var line = content.Substring(start, i - start).TrimEnd('\r');
            // A blank line (e.g. a bare Console.WriteLine()) is real output — dropping it here made
            // debug runs lose blank lines that a non-debug run (DrainReaderAsync, which forwards
            // every ReadLineAsync result unconditionally) keeps.
            emit?.Invoke(line, kind);
            start = i + 1;
        }
        buf.Clear();
        if (start < content.Length)
            buf.Append(content, start, content.Length - start);
    }

    /// <summary>Passes on what is left of an unfinished line, marked as partial.</summary>
    public void Flush()
    {
        if (_stdout.Length > 0)
        {
            emit?.Invoke(_stdout.ToString(), OutputKind.StandardOutputPartial);
            _stdout.Clear();
        }
        if (_stderr.Length > 0)
        {
            emit?.Invoke(_stderr.ToString(), OutputKind.StandardErrorPartial);
            _stderr.Clear();
        }
    }
}
