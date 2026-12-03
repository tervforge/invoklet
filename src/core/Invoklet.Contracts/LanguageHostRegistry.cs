using Invoklet.Contracts.IntelliSense;
using Invoklet.Contracts.Models;
using Invoklet.Format.MdRun;

namespace Invoklet.Contracts;

public sealed class LanguageHostRegistry : ILanguageHostRegistry
{
    private readonly Dictionary<string, ILanguage> _languages =
        new(StringComparer.OrdinalIgnoreCase);
    // The languages registered as ILanguageHostFactory: they run their own code, whatever platform they name.
    private readonly Dictionary<string, ILanguageHostFactory> _factories =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, IPlatform> _platforms =
        new(StringComparer.OrdinalIgnoreCase);
    // Registration order, which Dictionary doesn't promise once a language is unregistered.
    private readonly List<string> _order = [];

    public IReadOnlyList<string> SupportedLanguages => [.. _order];

    public IReadOnlyList<LanguageDescriptor> Languages =>
    [
        .. _order.Select(id => _languages[id]).Select(f =>
            new LanguageDescriptor(f.Language, f.DisplayName, f.Capabilities, f.EditorProfile.IconResourceKey)),
    ];

    public void Register(ILanguageHostFactory factory)
    {
        Register((ILanguage)factory);
        _factories.Add(factory.Language, factory);
    }

    public void Register(ILanguage language)
    {
        ArgumentNullException.ThrowIfNull(language);
        // A language is registered once: a plugin can't replace a built-in language or another plugin's. Unregister first to
        // replace one on purpose.
        if (!_languages.TryAdd(language.Language, language))
            throw new InvalidOperationException($"A language '{language.Language}' is already registered.");
        _order.Add(language.Language);
    }

    public void Register(IPlatform platform)
    {
        ArgumentNullException.ThrowIfNull(platform);
        // Same rule as for languages: a plugin can't replace a built-in platform or another plugin's.
        if (!_platforms.TryAdd(platform.Id, platform))
            throw new InvalidOperationException($"A platform '{platform.Id}' is already registered.");
    }

    public void Unregister(string language)
    {
        _factories.Remove(language);
        if (_languages.Remove(language))
            _order.RemoveAll(id => string.Equals(id, language, StringComparison.OrdinalIgnoreCase));
    }

    public bool IsRegistered(string language) => _languages.ContainsKey(language);

    public LanguageHostCapabilities GetCapabilities(string language) =>
        GetLanguage(language).Capabilities;

    public IReadOnlyDictionary<string, string> GetSnippets(string language) =>
        GetLanguage(language).Snippets;

    public EditorLanguageProfile GetEditorProfile(string language) =>
        GetLanguage(language).EditorProfile;

    public string GetDisplayName(string language) =>
        GetLanguage(language).DisplayName;

    // Null for a language that isn't registered, as for one without a template.
    public string? GetCodeForKind(string language, string code, MdRunKind kind, string indent = "    ") =>
        _languages.TryGetValue(language, out var registered) ? registered.CodeForKind(code, kind, indent) : null;

    public Task<IIntelliSenseService?> CreateIntelliSenseAsync(string language, CancellationToken cancellationToken) =>
        _languages.TryGetValue(language, out var registered) ? registered.CreateIntelliSenseAsync(cancellationToken) : Task.FromResult<IIntelliSenseService?>(null);

    public void WarmUpIntelliSense()
    {
        foreach (var id in _order.ToList()) _languages[id].WarmUpIntelliSense();
    }

    /// <summary>Given to every host this registry creates (see <see cref="LanguageHostBase.SecretSaver"/>).</summary>
    public Action<string, string?>? SecretSaver { get; set; }

    /// <summary>Given to every host this registry creates (see <see cref="LanguageHostBase.ScriptSecretSaver"/>).</summary>
    public Func<SecretAccess, string?, CancellationToken, Task<bool>>? ScriptSecretSaver { get; set; }

    /// <summary>Given to every host this registry creates (see <see cref="LanguageHostBase.SecretReader"/>).</summary>
    public Func<string, string?>? SecretReader { get; set; }

    /// <summary>Given to every host this registry creates (see <see cref="LanguageHostBase.SecretAccessApprover"/>).</summary>
    public Func<SecretAccess, CancellationToken, Task<bool>>? SecretAccessApprover { get; set; }

    /// <summary>Given to every host this registry creates (see <see cref="LanguageHostBase.PathReader"/>).</summary>
    public Func<string, string?>? PathReader { get; set; }

    public ILanguageHost Create(string language, ILanguageHostOptions? options = null)
    {
        var registered = GetLanguage(language);
        if (!_factories.TryGetValue(language, out var factory))
            throw new NotSupportedException($"The {registered.DisplayName} language is run by its platform, from an execution request.");
        return ConfigureStoreAccess(factory.Create(options));
    }

    public ILanguageHost Create(string language, ExecutionRequest request)
    {
        var registered = GetLanguage(language);
        if (_factories.TryGetValue(language, out var factory))
            return ConfigureStoreAccess(factory.Create(request));
        if (registered.PlatformId is not { } platformId || !_platforms.TryGetValue(platformId, out var platform))
            throw new InvalidOperationException(
                $"Language '{registered.Language}' needs the '{registered.PlatformId}' platform, which is not installed or is disabled.");
        return ConfigureStoreAccess(platform.Create(registered, request));
    }

    private ILanguageHost ConfigureStoreAccess(ILanguageHost host)
    {
        if (host is LanguageHostBase hostBase)
        {
            hostBase.SecretSaver = SecretSaver;
            hostBase.ScriptSecretSaver = ScriptSecretSaver;
            hostBase.SecretReader = SecretReader;
            hostBase.SecretAccessApprover = SecretAccessApprover;
            hostBase.PathReader = PathReader;
        }
        return host;
    }

    private ILanguage GetLanguage(string language)
    {
        if (!_languages.TryGetValue(language, out var registered))
            throw new InvalidOperationException($"No language host registered for '{language}'.");
        return registered;
    }
}
