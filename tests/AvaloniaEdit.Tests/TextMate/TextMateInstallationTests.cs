using Avalonia.Headless.XUnit;
using TextMateSharp.Grammars;
using TextMateSharp.Registry;
using TextMateSharp.Themes;
using Xunit;

namespace AvaloniaEdit.Tests.TextMate;

public class TextMateInstallationTests
{
    private const string MockScopeName = "source.mock";
    private const ThemeName MockThemeName = ThemeName.Abbys;

    #region Constructor tests
    [AvaloniaFact]
    public void Constructor_ShouldThrow_When_TextEditor_IsNull()
    {
        // arrange
        RegistryOptions registryOptions = new RegistryOptions(MockThemeName);

        // act & assert
        Assert.Throws<ArgumentNullException>(() =>
            new AvaloniaEdit.TextMate.TextMate.Installation(null, registryOptions));
    }

    [AvaloniaFact]
    public void Constructor_ShouldThrow_When_RegistryOptions_IsNull()
    {
        // arrange
        TextEditor textEditor = new TextEditor();

        // act & assert
        Assert.Throws<ArgumentNullException>(() =>
            new AvaloniaEdit.TextMate.TextMate.Installation(textEditor, null));
    }
    #endregion Constructor tests

    #region SetGrammar tests
    [AvaloniaFact]
    public void SetGrammar_ShouldThrow_When_Disposed()
    {
        // arrange
        TextEditor textEditor = new TextEditor();
        RegistryOptions registryOptions = new RegistryOptions(MockThemeName);
        AvaloniaEdit.TextMate.TextMate.Installation installation = AvaloniaEdit.TextMate.TextMate.InstallTextMate(
            textEditor, registryOptions);
        installation.Dispose();

        // act & assert
        Assert.Throws<ObjectDisposedException>(() => installation.SetGrammar(MockScopeName));
    }
    #endregion SetGrammar tests

    #region SetGrammarFile tests
    [AvaloniaFact]
    public void SetGrammarFile_ShouldThrow_When_Disposed()
    {
        // arrange
        TextEditor textEditor = new TextEditor();
        RegistryOptions registryOptions = new RegistryOptions(MockThemeName);
        AvaloniaEdit.TextMate.TextMate.Installation installation = AvaloniaEdit.TextMate.TextMate.InstallTextMate(
            textEditor, registryOptions);
        installation.Dispose();

        // act & assert
        Assert.Throws<ObjectDisposedException>(() => installation.SetGrammarFile("mock.tmLanguage"));
    }
    #endregion SetGrammarFile tests

    #region SetTheme tests
    [AvaloniaFact]
    public void SetTheme_ShouldThrow_When_Disposed()
    {
        // arrange
        TextEditor textEditor = new TextEditor();
        RegistryOptions registryOptions = new RegistryOptions(MockThemeName);
        AvaloniaEdit.TextMate.TextMate.Installation installation = AvaloniaEdit.TextMate.TextMate.InstallTextMate(
            textEditor, registryOptions);
        IRawTheme theme = registryOptions.GetDefaultTheme();
        installation.Dispose();

        // act & assert
        Assert.Throws<ObjectDisposedException>(() => installation.SetTheme(theme));
    }
    #endregion SetTheme tests

    #region TryGetThemeColor tests
    [AvaloniaFact]
    public void TryGetThemeColor_ShouldThrow_When_Disposed()
    {
        // arrange
        TextEditor textEditor = new TextEditor();
        RegistryOptions registryOptions = new RegistryOptions(MockThemeName);
        AvaloniaEdit.TextMate.TextMate.Installation installation = AvaloniaEdit.TextMate.TextMate.InstallTextMate(
            textEditor, registryOptions);
        installation.Dispose();

        // act & assert
        Assert.Throws<ObjectDisposedException>(() =>
            installation.TryGetThemeColor("foreground", out string _));
    }
    #endregion TryGetThemeColor tests

    #region Dispose tests
    [AvaloniaFact]
    public void Dispose_Should_Be_Idempotent()
    {
        // arrange
        TextEditor textEditor = new TextEditor();
        RegistryOptions registryOptions = new RegistryOptions(MockThemeName);
        AvaloniaEdit.TextMate.TextMate.Installation installation = AvaloniaEdit.TextMate.TextMate.InstallTextMate(
            textEditor, registryOptions);

        // act & assert
        Assert.Null(Record.Exception(() =>
        {
            installation.Dispose();
            installation.Dispose();
        }));
    }
    #endregion Dispose tests

    [AvaloniaFact]
    public void RegistryOptions_ShouldReturn_The_RegistryOptions_Passed_In_Constructor()
    {
        // arrange
        TextEditor textEditor = new TextEditor();
        RegistryOptions registryOptions = new RegistryOptions(MockThemeName);
        AvaloniaEdit.TextMate.TextMate.Installation installation = AvaloniaEdit.TextMate.TextMate.InstallTextMate(
            textEditor, registryOptions);

        // act
        IRegistryOptions result = installation.RegistryOptions;

        // assert
        Assert.Same(registryOptions, result);
    }
}
