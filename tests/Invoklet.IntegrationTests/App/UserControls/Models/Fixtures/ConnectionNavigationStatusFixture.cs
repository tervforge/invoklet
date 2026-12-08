using System.Collections.Concurrent;
using Invoklet.Contracts.Connections;
using Invoklet.Format.MdRun;
using Invoklet.Secrets;
using Invoklet.Services;
using Invoklet.Services.Connections;
using Invoklet.Tests.Fixtures.Connections;
using Invoklet.UserControls.Models;
using Moq;

namespace Invoklet.IntegrationTests;

// The connection tree over a real connection list and contract cache in a folder of its own that the fixture removes. Its
// background work runs at once on the test's thread, and what it sends back to its own thread waits until the test runs it
// (RunPosted): the contract reads, on the thread pool, then never race the rows the test looks at.
internal sealed class ConnectionNavigationStatusFixture : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("Invoklet-connection-status").FullName;

    public ContractDriver Driver { get; } = new();

    public QueuedThreads Threads { get; } = new();

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    public ConnectionNavigationViewModel CreateSut(params MdRunConnection[] connections)
    {
        var store = new FileConnectionStore(Path.Combine(_folder, "connections.json"));
        store.Save(connections, null);
        var drivers = new ConnectionDriverRegistry();
        drivers.Register(new HttpTestDriver());
        drivers.Register(Driver);
        var schemas = new ConnectionSchemas(drivers, Path.Combine(_folder, "schemas"),
            new ConnectionTools { GetPackageFolderAsync = (_, _, _) => Task.FromResult("") }, _ => null);
        var secrets = Mock.Of<ISecretStore>(s => s.LoadSnapshot() == new SecretStoreSnapshot(new[] { new Secret("token", "t0k") }, null));
        return new ConnectionNavigationViewModel(store, drivers, secrets: secrets, schemas: schemas, threads: Threads);
    }

    public static MdRunConnection Contract(string name) => new() { Name = name, Driver = "contract" };

    public static MdRunConnection Http(string name, string authorization) => new()
    {
        Name = name,
        Driver = "http",
        Params = new(StringComparer.Ordinal)
        {
            ["baseAddress"] = MdRunValue.Of("https://example.test/"),
            ["headers"] = MdRunValue.Map([new("Authorization", MdRunValue.Of(authorization))]),
        },
    };

    // Reads its contract only when the test lets it, failing or succeeding as told.
    internal sealed class ContractDriver : IConnectionSchemaDriver, ICSharpClientSource
    {
        public TaskCompletionSource<ConnectionSchema> Next { get; set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<bool> FetchStarted { get; set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public string Id => "contract";
        public string DisplayName => "Contract";
        public ConnectionCategory Category => ConnectionCategory.Database;
        public IReadOnlyList<ConnectionParam> Params => [];
        public IReadOnlyDictionary<string, string> Packages { get; } = new Dictionary<string, string>();
        public IReadOnlyList<string> Validate(MdRunConnection connection) => [];
        public Task<ConnectionTestResult> TestAsync(IReadOnlyDictionary<string, MdRunValue> resolvedParams, CancellationToken cancellationToken) =>
            Task.FromResult(new ConnectionTestResult(true, ""));
        public ConnectionClientCode CreateClient(MdRunConnection connection, ConnectionCodeContext context) => new("");
        public Task<ConnectionSchema> FetchSchemaAsync(IReadOnlyDictionary<string, MdRunValue> resolvedParams, ConnectionTools tools,
            CancellationToken cancellationToken)
        {
            FetchStarted.TrySetResult(true);
            return Next.Task.WaitAsync(cancellationToken);
        }

        public void Fails(string message)
        {
            Next = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Next.SetException(new InvalidOperationException(message));
        }

        public void Reads(string description)
        {
            Next = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Next.SetResult(new ConnectionSchema(description, [], ""));
        }
    }

    // The view model's threads under the test's control: the work is done at once, what is posted back waits in a queue.
    internal sealed class QueuedThreads : IViewModelThreads
    {
        private readonly ConcurrentQueue<Action> _posted = new();

        public Task<T> RunAsync<T>(Func<T> work) => Task.FromResult(work());

        public void Post(Action action) => _posted.Enqueue(action);

        /// <summary>Runs what was posted, and what that posts in turn, on the calling thread.</summary>
        public void RunPosted()
        {
            while (_posted.TryDequeue(out var action)) action();
        }
    }
}
