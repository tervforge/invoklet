using Invoklet.Contracts.Connections;
using Invoklet.Contracts.Models;
using Invoklet.Format.MdRun;
using Invoklet.Services;
using Moq;

namespace Invoklet.NonUI.Tests.App.Services.Fixtures;

internal sealed class ScriptSettingsEditorFixture
{
    public Mock<IScriptSettingsView> View { get; } = new();
    public MdRunFrontMatter Settings { get; } = new();
    public static DotnetSdk Net8 { get; } = new("net8.0", "net8.0", "8.0.0", ".NET 8");
    public static DotnetSdk Latest { get; } = new("net10.0", "net10.0", "10.0.0", ".NET 10");

    public ScriptSettingsEditorFixture()
    {
        View.SetupGet(view => view.FrontMatter).Returns(Settings);
        View.SetupGet(view => view.LatestSdk).Returns(Latest);
    }

    public ScriptSettingsEditor CreateSut() => new(View.Object, new ConnectionDriverRegistry());

    /// <summary>Records the view's calls in order.</summary>
    public List<string> RecordCalls()
    {
        var calls = new List<string>();
        View.Setup(view => view.ApplyKindTemplate(It.IsAny<MdRunKind>())).Callback(() => calls.Add("template"));
        View.Setup(view => view.RefreshUsings()).Callback(() => calls.Add("usings"));
        View.Setup(view => view.RefreshArguments()).Callback(() => calls.Add("arguments"));
        View.Setup(view => view.RefreshKind()).Callback(() => calls.Add("kind"));
        View.Setup(view => view.RefreshContext()).Callback(() => calls.Add("context"));
        View.Setup(view => view.Reanalyze()).Callback(() => calls.Add("reanalyze"));
        View.Setup(view => view.ShowProjectInfo()).Callback(() => calls.Add("info"));
        View.Setup(view => view.Commit()).Callback(() => calls.Add("commit"));
        return calls;
    }
}
