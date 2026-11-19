using Invoklet.Contracts.Models;

namespace Invoklet.Contracts;

// Runs the code of the languages that name it (ILanguage.PlatformId): builds a host for one run of one
// of them.
public interface IPlatform
{
    string Id { get; }

    ILanguageHost Create(ILanguage language, ExecutionRequest request);
}
