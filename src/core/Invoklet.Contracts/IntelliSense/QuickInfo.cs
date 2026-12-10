namespace Invoklet.Contracts.IntelliSense;

public interface IQuickInfoResult
{
    // The hovered symbol's signature, classified for syntax highlighting.
    IReadOnlyList<DisplayTextSegment> Signature { get; }

    // Plain-text XML-doc <summary>, or null if the symbol has none.
    string? Summary { get; }

    // What the signature and summary leave out, one plain-text entry each, shown below them: what a method returns
    // and throws, remarks, type arguments, anonymous types, captured variables, whether a value may be null there.
    IReadOnlyList<string> Details => [];
}
