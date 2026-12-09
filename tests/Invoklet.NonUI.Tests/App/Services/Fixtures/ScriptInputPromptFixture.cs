using Invoklet.Contracts;
using Invoklet.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Invoklet.NonUI.Tests.App.Services.Fixtures;

internal sealed class ScriptInputPromptFixture
{
    public Mock<IScriptInputView> View { get; } = new();
    public Mock<ILanguageHost> Host { get; } = new();
    public RunLifecycle Run { get; } = new();
    public CancellationTokenSource RunCts { get; } = new();

    public ScriptInputPromptFixture()
    {
        View.SetupGet(view => view.RunningHost).Returns(Host.Object);
        View.SetupGet(view => view.RunToken).Returns(RunCts.Token);
        Host.Setup(host => host.SendInputAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
    }

    public ScriptInputPrompt CreateSut() => new(View.Object, Run, NullLogger.Instance);

    /// <summary>The bar shows <paramref name="text"/> typed in, masked for a password.</summary>
    public void Typed(string text, bool masked = false)
    {
        View.SetupGet(view => view.IsPromptVisible).Returns(true);
        View.SetupGet(view => view.PromptText).Returns(text);
        View.SetupGet(view => view.IsPromptMasked).Returns(masked);
    }
}
