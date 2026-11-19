using Invoklet.Contracts;
using Microsoft.Extensions.Logging;

namespace Invoklet.Languages.DotnetCommon;

// A language the .NET platform runs (see DotnetPlatform): the platform builds the options of a run,
// the language its own host.
public interface IDotnetLanguage : ILanguage
{
    ILanguageHost CreateHost(CompiledDotnetLanguageHostOptions options, ILoggerFactory loggerFactory);
}
