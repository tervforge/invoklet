using Avalonia.Styling;
using Invoklet.Avalonia.Themes;
using Invoklet.Contracts;
using Invoklet.Contracts.IntelliSense;
using Invoklet.Format.MdRun;
using Invoklet.Services;
using Invoklet.Services.BuildCache;
using Invoklet.Services.Preferences;
using Invoklet.UserControls;
using Invoklet.UserControls.Models;
using Moq;

namespace Invoklet.Runtime.UI.Tests.App.UserControls.Fixtures;

// An untitled tab whose editor services are a mock, so a test sees what the tab hands them.
internal sealed class EditorTabArgumentContractFixture
{
    public Mock<IIntelliSenseService> IntelliSense { get; } = new();

    public Mock<IPreferencesService> Preferences { get; } = new();

    public Mock<IThemeService> Theme { get; } = new();

    public EditorTabArgumentContractFixture()
    {
        Preferences.Setup(p => p.Editor).Returns(new EditorSettings());
        Preferences.Setup(p => p.CSharp).Returns(new CSharpLanguageSettings());
        Preferences.Setup(p => p.Keyboard).Returns(new KeyboardSettings());
        Preferences.Setup(p => p.Layout).Returns(new LayoutSettings());
        Preferences.Setup(p => p.Session).Returns(new SessionSettings());
        Theme.Setup(t => t.CurrentTheme).Returns(new ActiveTheme(
            new InterfaceTheme("Test", ThemeVariant.Dark, true),
            new EditorTheme("Test", TextMateSharp.Grammars.ThemeName.DarkPlus, true)));
    }

    public static MdRunDocument CreateDocumentWithArgument(string name) => new()
    {
        FrontMatter = new MdRunFrontMatter
        {
            Arguments = [new MdRunArgument { Name = name, Type = MdRunArgumentType.String, Default = MdRunValue.Of("dev") }],
        },
        RunCode = "",
    };

    public EditorsTabItemControl CreateSut() => new(
        new EditorTabItemViewModel(null, [], Preferences.Object, new Mock<IEditorTabActions>().Object),
        Theme.Object, new Mock<IWindowService>().Object, new Mock<ILanguageHostRegistry>().Object, Preferences.Object,
        IntelliSense.Object, new Mock<IBuildCacheService>().Object);
}
