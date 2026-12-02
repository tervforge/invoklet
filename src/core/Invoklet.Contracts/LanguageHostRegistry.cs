using Invoklet.Contracts.IntelliSense;
using Invoklet.Contracts.Models;
using Invoklet.Format.MdRun;

namespace Invoklet.Contracts;

public sealed class LanguageHostRegistry : ILanguageHostRegistry
{
    private readonly Dictionary<string, ILanguageHostFactory> _factories =
        new(StringComparer.OrdinalIgnoreCase);
    // Registration order, which Dictionary doesn't promise once a language is unregistered.
    private readonly List<string> _order = [];

    public IReadOnlyList<string> SupportedLanguages => [.. _order];

    public IReadOnlyList<LanguageDescriptor> Languages =>
    [
        .. _order.Select(id => _factories[id]).Select(f =>
            new LanguageDescriptor(f.Language, f.DisplayName, f.Capabilities, f.EditorProfile.IconResourceKey)),
    ];

    public void Register(ILanguageHostFactory factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        // A language is registered once: a plugin can't replace a built-in language or another plugin's. Unregister first to
        // replace one on purpose.
        if (!_factories.TryAdd(factory.Language, factory))
            throw new InvalidOperationException($"A language '{factory.Language}' is already registered.");
        _order.Add(factory.Language);
    }

    public void Unregister(string language)
    {
        if (_factories.Remove(language))
            _order.RemoveAll(id => string.Equals(id, language, StringComparison.OrdinalIgnoreCase));
    }

    public bool IsRegistered(string language) => _factories.ContainsKey(language);

    public LanguageHostCapabilities GetCapabilities(string language) =>
        GetFactory(language).Capabilities;

    public IReadOnlyDictionary<string, string> GetSnippets(string language) =>
        GetFactory(language).Snippets;

    public EditorLanguageProfile GetEditorProfile(string language) =>
        GetFactory(language).EditorProfile;

    public string GetDisplayName(string language) =>
        GetFactory(language).DisplayName;

    // Null for a language that isn't registered, as for one without a template.
    public string? GetCodeForKind(string language, string code, MdRunKind kind, string indent = "    ") =>
        _factories.TryGetValue(language, out var factory) ? factory.CodeForKind(code, kind, indent) : null;

    public Task<IIntelliSenseService?> CreateIntelliSenseAsync(string language, CancellationToken cancellationToken) =>
        _factories.TryGetValue(language, out var factory) ? factory.CreateIntelliSenseAsync(cancellationToken) : Task.FromResult<IIntelliSenseService?>(null);

    public void WarmUpIntelliSense()
    {
        foreach (var id in _order.ToList()) _factories[id].WarmUpIntelliSense();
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

    public ILanguageHost Create(string language, ILanguageHostOptions? options = null) =>
        ConfigureStoreAccess(GetFactory(language).Create(options));

    public ILanguageHost Create(string language, ExecutionRequest request) =>
        ConfigureStoreAccess(GetFactory(language).Create(request));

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

    private ILanguageHostFactory GetFactory(string language)
    {
        if (!_factories.TryGetValue(language, out var factory))
            throw new InvalidOperationException($"No language host registered for '{language}'.");
        return factory;
    }
}
