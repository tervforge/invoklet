using Microsoft.Extensions.Logging;

namespace Invoklet.Logging;

public sealed class FileLoggerProvider(string outDir) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new FileLogger(outDir, categoryName);

    public void Dispose()
    {
    }
}
