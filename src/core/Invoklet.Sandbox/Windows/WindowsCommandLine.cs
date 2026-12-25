using System.Text;

namespace Invoklet.Sandbox.Windows;

/// <summary>Builds the one command line CreateProcess takes from a program and its arguments, quoted so that the
/// C runtime and CommandLineToArgvW split it back into the same arguments, as <see cref="System.Diagnostics.Process"/>
/// does with its ArgumentList.</summary>
internal static class WindowsCommandLine
{
    public static string Build(string program, IEnumerable<string> arguments)
    {
        var line = new StringBuilder();
        Append(line, program);
        foreach (var argument in arguments)
        {
            line.Append(' ');
            Append(line, argument);
        }
        return line.ToString();
    }

    private static void Append(StringBuilder line, string argument)
    {
        if (argument.Length > 0 && argument.IndexOfAny([' ', '\t', '"']) < 0)
        {
            line.Append(argument);
            return;
        }

        line.Append('"');
        var index = 0;
        while (index < argument.Length)
        {
            var backslashes = 0;
            while (index < argument.Length && argument[index] == '\\')
            {
                backslashes++;
                index++;
            }

            if (index == argument.Length)
            {
                // Before the closing quote every backslash is doubled, so none of them escapes it.
                line.Append('\\', backslashes * 2);
            }
            else if (argument[index] == '"')
            {
                line.Append('\\', (backslashes * 2) + 1).Append('"');
                index++;
            }
            else
            {
                line.Append('\\', backslashes).Append(argument[index]);
                index++;
            }
        }
        line.Append('"');
    }
}
