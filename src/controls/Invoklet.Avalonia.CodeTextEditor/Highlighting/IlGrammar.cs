using AvaloniaEdit;
using AvaloniaEdit.TextMate;
using TextMateSharp.Grammars;
using TextMateSharp.Internal.Grammars.Reader;
using TextMateSharp.Internal.Types;
using TextMateSharp.Registry;
using TextMateSharp.Themes;

namespace Invoklet.Avalonia.CodeTextEditor.Highlighting;

/// <summary>
/// The TextMate grammar for common ILAsm text, as <c>ildasm</c> and the Assembly Explorer print it.
/// TextMateSharp's bundled grammars have none. Covered: <c>//</c> and <c>/* */</c> comments, double-quoted
/// strings with escapes, <c>IL_xxxx</c> labels, <c>.directives</c> (<c>.ctor</c>/<c>.cctor</c> as names),
/// every <see cref="System.Reflection.Emit.OpCodes"/> mnemonic, primitive types and <c>native int</c>,
/// <c>[assembly]</c> references, <c>!0</c>/<c>!!0</c> generic parameters, declaration and calling-convention
/// keywords, hexadecimal/decimal/floating-point numbers and <c>'quoted'</c> names. Not covered: signature
/// grammar (type names stay unscoped), <c>.data</c> byte blobs and preprocessor-style constructs.
/// </summary>
public static class IlGrammar
{
    public const string ScopeName = "source.il";

    private const string ResourceName = "Invoklet.Avalonia.CodeTextEditor.Highlighting.il.tmLanguage.json";

    public static IRawGrammar Load()
    {
        using var stream = typeof(IlGrammar).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"The embedded resource '{ResourceName}' is missing.");
        using var reader = new StreamReader(stream);
        return GrammarReader.ReadGrammarSync(reader);
    }
}

/// <summary>
/// The bundled TextMate registry plus <see cref="IlGrammar"/> and the C# 15 additions of <see cref="CSharpGrammar"/>: every other
/// scope and every theme come from <paramref name="inner"/>, so these grammars follow the editor's theme like any other language.
/// </summary>
public sealed class InvokletRegistryOptions(RegistryOptions inner, IRawTheme? theme = null) : IRegistryOptions
{
    public RegistryOptions Inner { get; } = inner;

    public IRawGrammar GetGrammar(string scopeName) => scopeName switch
    {
        IlGrammar.ScopeName => IlGrammar.Load(),
        CSharpGrammar.ScopeName => CSharpGrammar.Load() ?? Inner.GetGrammar(scopeName),
        _ => Inner.GetGrammar(scopeName),
    };

    public ICollection<string> GetInjections(string scopeName) =>
        scopeName == IlGrammar.ScopeName ? [] : Inner.GetInjections(scopeName);

    public IRawTheme GetTheme(string scopeName) => Inner.GetTheme(scopeName);

    public IRawTheme GetDefaultTheme() => theme ?? Inner.GetDefaultTheme();
}

/// <summary>
/// IL highlighting for a plain <see cref="TextEditor"/> (a read-only IL view, not a <see cref="CodeTextEditor"/>).
/// Install it once the editor is in the visual tree: TextMate redraws the text view as it installs.
/// </summary>
public sealed class IlHighlighting : IDisposable
{
    private readonly TextMate.Installation _installation;

    private IlHighlighting(TextEditor editor, RegistryOptions options, IRawTheme? theme)
    {
        _installation = editor.InstallTextMate(new InvokletRegistryOptions(options, theme));
        _installation.SetGrammar(IlGrammar.ScopeName);
    }

    public static IlHighlighting Install(TextEditor editor, ThemeName theme) => new(editor, new RegistryOptions(theme), null);

    public static IlHighlighting Install(TextEditor editor, IRawTheme theme) => new(editor, new RegistryOptions(ThemeName.DarkPlus), theme);

    public string GrammarScope => IlGrammar.ScopeName;

    public void SetTheme(ThemeName theme) => SetTheme(new RegistryOptions(theme).GetDefaultTheme());

    public void SetTheme(IRawTheme theme) => _installation.SetTheme(theme);

    internal TextMate.Installation Installation => _installation;

    public void Freeze() => _installation.Freeze();

    public void Resume() => _installation.Resume();

    public void Dispose() => _installation.Dispose();
}
