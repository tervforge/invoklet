using Invoklet.Contracts.IntelliSense;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.QuickInfo;

namespace Invoklet.Languages.CSharp.IntelliSense.Features;

/// <summary>What Roslyn's own quick info says about a position: the description (<c>(local constant) int Max = 5</c>,
/// <c>(+ 7 overloads)</c>) as the signature, and the sections the summary leaves out (returns, exceptions, remarks,
/// type arguments, anonymous types, captured variables, whether a value may be null there) as plain lines.</summary>
internal static class RoslynQuickInfo
{
    internal sealed record Info(IReadOnlyList<DisplayTextSegment> Description, IReadOnlyList<string> Details);

    internal static async Task<Info?> GetAsync(Document document, int position, CancellationToken ct)
    {
        if (QuickInfoService.GetService(document) is not { } service) return null;
        if (await service.GetQuickInfoAsync(document, position, ct) is not { } item) return null;

        var description = item.Sections.FirstOrDefault(s => s.Kind == QuickInfoSectionKinds.Description);
        if (description is null || description.TaggedParts.IsEmpty) return null;

        // The summary is read from the symbol itself, as completion and signature help do.
        var details = item.Sections
            .Where(s => s.Kind is not (QuickInfoSectionKinds.Description or QuickInfoSectionKinds.DocumentationComments))
            .Select(s => Normalize(WithoutWrapper(s.Text)))
            .Where(text => text.Length > 0)
            .ToList();
        return new Info(ToSegments(description.TaggedParts), details);
    }

    private static List<DisplayTextSegment> ToSegments(IEnumerable<TaggedText> parts)
    {
        var segments = new List<DisplayTextSegment>();
        var skipDot = false;
        foreach (var part in parts)
        {
            // A member of a program's script reads as `__InvokletProgram.Name`: the hidden class is the user's top level.
            if (part.Text == MdRunKindTransform.ProgramWrapperClassName) { skipDot = true; continue; }
            if (skipDot && part.Text == ".") { skipDot = false; continue; }
            skipDot = false;
            segments.Add(new DisplayTextSegment(part.Text, ToKind(part.Tag)));
        }
        return segments;
    }

    private static string WithoutWrapper(string text) =>
        text.Replace(MdRunKindTransform.ProgramWrapperClassName + ".", "", StringComparison.Ordinal);

    // Sections start with a line break and indent their lines (`\r\nTypes:\r\n    'a is new { int A }`).
    private static string Normalize(string text) =>
        string.Join('\n', text.Split('\n').Select(line => line.TrimEnd('\r')).SkipWhile(string.IsNullOrWhiteSpace)).Trim();

    private static SemanticTokenKind ToKind(string tag) => tag switch
    {
        TextTags.Keyword => SemanticTokenKind.Keyword,
        TextTags.Class or TextTags.Record => SemanticTokenKind.ClassName,
        TextTags.Struct or TextTags.RecordStruct => SemanticTokenKind.StructName,
        TextTags.Interface => SemanticTokenKind.InterfaceName,
        TextTags.Enum => SemanticTokenKind.EnumName,
        TextTags.Delegate => SemanticTokenKind.DelegateName,
        TextTags.TypeParameter => SemanticTokenKind.TypeParameterName,
        TextTags.Method => SemanticTokenKind.MethodName,
        TextTags.ExtensionMethod => SemanticTokenKind.ExtensionMethodName,
        TextTags.Property => SemanticTokenKind.PropertyName,
        TextTags.Field or TextTags.Constant or TextTags.EnumMember => SemanticTokenKind.FieldName,
        TextTags.Event => SemanticTokenKind.EventName,
        TextTags.Namespace => SemanticTokenKind.NamespaceName,
        TextTags.Local or TextTags.RangeVariable => SemanticTokenKind.LocalName,
        TextTags.Parameter => SemanticTokenKind.ParameterName,
        _ => SemanticTokenKind.None,
    };
}
