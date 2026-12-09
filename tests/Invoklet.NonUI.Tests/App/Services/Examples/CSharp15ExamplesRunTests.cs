using System.Collections.Concurrent;
using Invoklet.Build.Core.Models;
using Invoklet.Contracts.Models;
using Invoklet.Format.MdRun;
using Invoklet.Languages.CSharp;
using Invoklet.Languages.DotnetCommon;
using Invoklet.Languages.DotnetCommon.Sdk;
using Invoklet.NonUI.Tests.Infrastructure;
using Invoklet.Services.Examples;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Invoklet.NonUI.Tests.App.Services.Examples;

// The C# 15 samples compile and run on .NET 11 as they are bundled (skipped without the .NET 11 SDK).
[Trait("Category", "Integration")]
[Trait("Category", "RealBuild")]
[Collection(RealBuildTestCollection.Name)]
public class CSharp15ExamplesRunTests
{
    public static TheoryData<string> CSharp15Examples() =>
        new(ExampleScripts.All.Where(e => e.Folder == "csharp-15").Select(e => e.Id));

    [Theory]
    [MemberData(nameof(CSharp15Examples))]
    public async Task Example_Should_RunWithoutErrors(string id)
    {
        var sdk = new DotnetSdkProvider().Get().FirstOrDefault(s => s.TargetFrameworkMoniker == "net11.0");
        if (sdk is null) return;
        var example = ExampleScripts.All.Single(e => e.Id == id);
        var document = Assert.IsType<MdRunDocument>(MdRunParser.Parse(example.Text).Document);
        Assert.Equal("net11.0", document.FrontMatter.TargetSdk.ToString());
        var outputDir = Directory.CreateTempSubdirectory("Invoklet-csharp15-example").FullName;
        try
        {
            var options = new CompiledDotnetLanguageHostOptions
            {
                Platform = sdk,
                ExecutionOptions = new ExecutionOptions
                {
                    WorkingDirectory = outputDir,
                    Runtime = new RuntimeOptions { RuntimePath = "dotnet" },
                    Debugger = new DebuggerOptions { DebuggerPath = "" },
                },
                OutputDirectory = outputDir,
                RuntimeLibPath = new CSharpReferenceService().GetExtensionReference(),
                Kind = document.FrontMatter.Kind,
            };
            await using var host = new CSharpLanguageHost(options, NullLoggerFactory.Instance);
            var errors = new ConcurrentQueue<string>();
            var dumps = new ConcurrentQueue<string>();
            var result = await host.RunAsync(document.RunCode, (data, kind) =>
                {
                    if (kind == OutputKind.StandardError) errors.Enqueue(data);
                    else if (kind == OutputKind.DumpHtml) dumps.Enqueue(data);
                }, TestContext.Current.CancellationToken)
                .WaitAsync(TimeSpan.FromMinutes(2), TestContext.Current.CancellationToken);

            Assert.True(result.Succeeded, string.Join('\n', errors));
            Assert.Empty(errors);
            Assert.NotEmpty(dumps);
        }
        finally
        {
            try { Directory.Delete(outputDir, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
