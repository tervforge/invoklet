using Invoklet.Contracts;
using Invoklet.Contracts.Models;
using Microsoft.Extensions.Logging;

namespace Invoklet.Languages.DotnetCommon;

// Runs the .NET languages: compiles a run's code against the request's references and Invoklet.Runtime.
public sealed class DotnetPlatform(ILoggerFactory loggerFactory, IRuntimeReferenceLocator runtimeReferences) : IPlatform
{
    public const string PlatformId = "dotnet";

    public string Id => PlatformId;

    public ILanguageHost Create(ILanguage language, ExecutionRequest request)
    {
        if (language is not IDotnetLanguage dotnetLanguage)
            throw new ArgumentException($"The {language.DisplayName} language does not run on the .NET platform.", nameof(language));
        return dotnetLanguage.CreateHost(
            CompiledDotnetLanguageHostOptions.From(request, runtimeReferences.GetRuntimeAssemblyPath()), loggerFactory);
    }
}
