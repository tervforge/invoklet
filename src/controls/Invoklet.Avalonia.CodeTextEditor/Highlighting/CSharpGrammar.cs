using System.Text.Json.Nodes;
using TextMateSharp.Grammars;
using TextMateSharp.Internal.Grammars.Reader;
using TextMateSharp.Internal.Types;

namespace Invoklet.Avalonia.CodeTextEditor.Highlighting;

/// <summary>
/// TextMateSharp's bundled C# grammar plus the C# 15 declarations it predates: <c>union Name</c> and the
/// <c>closed</c> modifier. Each is a keyword only where it starts a declaration, so a variable named
/// <c>union</c> or <c>closed</c> stays an identifier.
/// </summary>
public static class CSharpGrammar
{
    public const string ScopeName = "source.cs";

    private const string ResourceName = "TextMateSharp.Grammars.Resources.Grammars.csharp.syntaxes.csharp.tmLanguage.json";

    // Modifiers that may stand between `closed` and the kind of type it closes.
    private const string Modifiers = @"(?:\s+(?:public|protected|internal|private|abstract|sealed|static|partial|unsafe|file|record))*";

    /// <summary>The extended grammar for the C# scope and null for any other, for a registry that takes the bundled grammar otherwise.</summary>
    public static IRawGrammar? ForScope(string scopeName) => scopeName == ScopeName ? Load() : null;

    /// <summary>The extended grammar, or null when the bundled one is not where it was, so the caller keeps the bundled one.</summary>
    public static IRawGrammar? Load()
    {
        using var stream = typeof(RegistryOptions).Assembly.GetManifestResourceStream(ResourceName);
        if (stream is null || JsonNode.Parse(stream) is not JsonObject grammar
            || grammar["repository"] is not JsonObject repository
            || repository["type-declarations"]?["patterns"] is not JsonArray declarations)
            return null;

        repository["union-declaration"] = new JsonObject
        {
            ["match"] = @"(?<!\.)\b(union)\b\s+(@?[_[:alpha:]][_[:alnum:]]*)",
            ["captures"] = new JsonObject
            {
                ["1"] = new JsonObject { ["name"] = "storage.type.union.cs" },
                ["2"] = new JsonObject { ["name"] = "entity.name.type.struct.cs" },
            },
        };
        repository["closed-modifier"] = new JsonObject
        {
            ["match"] = @"(?<!\.)\b(closed)\b(?=" + Modifiers + @"\s+(?:class|interface|record)\b)",
            ["name"] = "storage.modifier.closed.cs",
        };
        declarations.Insert(0, new JsonObject { ["include"] = "#union-declaration" });
        declarations.Insert(0, new JsonObject { ["include"] = "#closed-modifier" });

        using var reader = new StreamReader(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(grammar.ToJsonString())));
        return GrammarReader.ReadGrammarSync(reader);
    }
}
