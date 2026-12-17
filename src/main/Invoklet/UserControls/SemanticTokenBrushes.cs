using Avalonia.Media;
using Invoklet.Contracts.IntelliSense;

namespace Invoklet.UserControls;

// TODO: This all has something to do with the theming system and styles, should be moved into Themes
// The single source of truth for SemanticTokenKind → color, shared by SemanticHighlighter (live
// editor text) and by anything rendering a DisplayTextSegment signature outside the main text view
// (completion/signature-help/quick-info tooltips). Keeping one palette
// means a tooltip's syntax colors always match the editor's, without a second color table to drift.
internal static class SemanticTokenBrushes
{
    public static IBrush? GetBrush(SemanticTokenKind kind, bool isDark) => isDark ? GetDarkBrush(kind) : GetLightBrush(kind);

    // VS Code Dark+ palette
    private static IBrush? GetDarkBrush(SemanticTokenKind kind) => kind switch
    {
        SemanticTokenKind.ClassName or SemanticTokenKind.StructName or
        SemanticTokenKind.EnumName or SemanticTokenKind.DelegateName or
        SemanticTokenKind.TypeParameterName
            => new SolidColorBrush(Color.FromRgb(0x4E, 0xC9, 0xB0)),
        SemanticTokenKind.InterfaceName
            => new SolidColorBrush(Color.FromRgb(0xB8, 0xD7, 0xA3)),
        SemanticTokenKind.MethodName or SemanticTokenKind.ExtensionMethodName
            => new SolidColorBrush(Color.FromRgb(0xDC, 0xDC, 0xAA)),
        SemanticTokenKind.PropertyName or SemanticTokenKind.FieldName or
        SemanticTokenKind.EventName or SemanticTokenKind.NamespaceName
            => new SolidColorBrush(Color.FromRgb(0x9C, 0xDC, 0xFE)),
        SemanticTokenKind.Keyword
            => new SolidColorBrush(Color.FromRgb(0x56, 0x9C, 0xD6)),
        SemanticTokenKind.EmbeddedText => new SolidColorBrush(Color.FromRgb(0xD4, 0xD4, 0xD4)),
        SemanticTokenKind.EmbeddedString => new SolidColorBrush(Color.FromRgb(0xCE, 0x91, 0x78)),
        SemanticTokenKind.EmbeddedComment => new SolidColorBrush(Color.FromRgb(0x6A, 0x99, 0x55)),
        SemanticTokenKind.EmbeddedNumber => new SolidColorBrush(Color.FromRgb(0xB5, 0xCE, 0xA8)),
        _ => null,
    };

    // VS 2022 Light palette
    private static IBrush? GetLightBrush(SemanticTokenKind kind) => kind switch
    {
        SemanticTokenKind.ClassName or SemanticTokenKind.StructName or
        SemanticTokenKind.EnumName or SemanticTokenKind.DelegateName or
        SemanticTokenKind.TypeParameterName or SemanticTokenKind.InterfaceName
            => new SolidColorBrush(Color.FromRgb(0x26, 0x7F, 0x99)),
        SemanticTokenKind.MethodName or SemanticTokenKind.ExtensionMethodName
            => new SolidColorBrush(Color.FromRgb(0x79, 0x5E, 0x26)),
        SemanticTokenKind.PropertyName or SemanticTokenKind.FieldName or
        SemanticTokenKind.EventName or SemanticTokenKind.NamespaceName
            => new SolidColorBrush(Color.FromRgb(0x00, 0x10, 0x80)),
        SemanticTokenKind.Keyword
            => new SolidColorBrush(Color.FromRgb(0x00, 0x00, 0xFF)),
        SemanticTokenKind.EmbeddedText => Brushes.Black,
        SemanticTokenKind.EmbeddedString => new SolidColorBrush(Color.FromRgb(0xA3, 0x15, 0x15)),
        SemanticTokenKind.EmbeddedComment => new SolidColorBrush(Color.FromRgb(0x00, 0x80, 0x00)),
        SemanticTokenKind.EmbeddedNumber => new SolidColorBrush(Color.FromRgb(0x09, 0x86, 0x58)),
        _ => null,
    };
}
