using AvaloniaEdit.Document;
using Invoklet.Contracts.IntelliSense;
using Invoklet.Services;
using Moq;

namespace Invoklet.NonUI.Tests.App.Services.Fixtures;

internal sealed class SymbolRenameFixture
{
    public const string Code = "var n = 1; n++;";

    public Mock<ISymbolRenameView> View { get; } = new();
    public Mock<IIntelliSenseService> IntelliSense { get; } = new();
    public TextDocument Document { get; } = new(Code);

    public SymbolRenameFixture()
    {
        View.SetupGet(view => view.Document).Returns(() => Document);
        View.SetupGet(view => view.CaretOffset).Returns(4);
        IntelliSense.Setup(item => item.GetRenameInfoAsync(Code, 4, It.IsAny<CancellationToken>())).ReturnsAsync(RenameOfN());
    }

    public SymbolRename CreateSut() => new(View.Object, IntelliSense.Object);

    // The two occurrences of "n" in Code.
    private static IRenameInfo RenameOfN()
    {
        var info = new Mock<IRenameInfo>();
        info.SetupGet(item => item.CurrentName).Returns("n");
        info.SetupGet(item => item.Spans).Returns([Span(4), Span(11)]);
        return info.Object;
    }

    private static IDocumentHighlightSpan Span(int start)
    {
        var span = new Mock<IDocumentHighlightSpan>();
        span.SetupGet(item => item.Start).Returns(start);
        span.SetupGet(item => item.Length).Returns(1);
        return span.Object;
    }
}
