using System.Text;

namespace Invoklet.Sandbox.Windows;

/// <summary>Builds the environment block CreateProcess takes with CREATE_UNICODE_ENVIRONMENT: every
/// <c>name=value</c> ended by a null character, sorted by name without case, and one more null at the end.</summary>
internal static class WindowsEnvironmentBlock
{
    /// <param name="environment">The variables; a null value leaves the variable out.</param>
    /// <param name="overrides">Variables set on top of <paramref name="environment"/>, replacing any of the same name.</param>
    public static string Build(
        IEnumerable<KeyValuePair<string, string?>> environment, IEnumerable<KeyValuePair<string, string>> overrides)
    {
        var variables = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in environment)
        {
            if (value is not null && name.Length > 0)
                variables[name] = value;
        }
        foreach (var (name, value) in overrides)
            variables[name] = value;

        var block = new StringBuilder();
        foreach (var (name, value) in variables)
            block.Append(name).Append('=').Append(value).Append('\0');
        if (variables.Count == 0)
            block.Append('\0');
        return block.Append('\0').ToString();
    }
}
