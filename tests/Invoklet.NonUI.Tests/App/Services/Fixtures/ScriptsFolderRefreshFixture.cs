using Avalonia.Threading;
using Invoklet.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Invoklet.NonUI.Tests.App.Services.Fixtures;

internal sealed class ScriptsFolderRefreshFixture
{
    public Queue<TaskCompletionSource<IReadOnlyList<FileSystemItem>>> Walks { get; } = new();
    public List<IReadOnlyList<FileSystemItem>> Applied { get; } = [];
    public List<Exception> Reported { get; } = [];

    public ScriptsFolderRefresh CreateSut() => new(
        _ =>
        {
            var walk = new TaskCompletionSource<IReadOnlyList<FileSystemItem>>();
            Walks.Enqueue(walk);
            return walk.Task;
        },
        Applied.Add,
        Reported.Add,
        NullLogger.Instance,
        Mock.Of<IDispatcher>(),
        TimeSpan.Zero);

    public static IReadOnlyList<FileSystemItem> Tree(string name) => [new FileSystemItem(name, false, name, null)];
}
