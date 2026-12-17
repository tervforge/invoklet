namespace Invoklet.Contracts.IntelliSense;

public enum SemanticTokenKind
{
    None,
    ClassName, StructName, InterfaceName, EnumName, DelegateName,
    TypeParameterName, MethodName, ExtensionMethodName,
    PropertyName, FieldName, EventName,
    NamespaceName, LocalName, ParameterName,

    Keyword,
    EmbeddedText, EmbeddedString, EmbeddedComment, EmbeddedNumber,
}

public interface ISemanticToken
{
    int StartOffset { get; }
    int Length { get; }
    SemanticTokenKind Kind { get; }
}

// A single classified run of text used to render a member/method signature with syntax highlighting
// in completion/signature-help/quick-info tooltips. Emphasis marks the
// currently-active parameter in a signature-help header.
public readonly record struct DisplayTextSegment(string Text, SemanticTokenKind Kind, bool Emphasis = false);
