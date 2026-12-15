using System.Collections.Concurrent;
using System.Globalization;
using Invoklet.Build.Core.Models;
using Invoklet.Contracts.Models;
using Invoklet.Format.MdRun;
using Invoklet.Languages.CSharp;
using Invoklet.Languages.DotnetCommon;
using Invoklet.Languages.DotnetCommon.Sdk;
using Invoklet.NonUI.Tests.Infrastructure;
using Invoklet.Services.Examples;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Invoklet.NonUI.Tests.App.Services.Examples;

// The "C# N" samples: each shows the features of its own C# version, targets the oldest .NET whose
// default C# has them, and runs as it is bundled.
[Trait("Category", "Integration")]
[Trait("Category", "RealBuild")]
[Collection(RealBuildTestCollection.Name)]
public class CSharpVersionExamplesTests
{
    public static TheoryData<string> VersionExamples() =>
        new(ExampleScripts.All.Where(e => CSharpVersion(e) is not null).Select(e => e.Id));

    [Fact]
    public void EveryCSharpVersion_Should_HaveSamples_From9To15() =>
        Assert.Equal(Enumerable.Range(9, 7), ExampleScripts.All.Select(CSharpVersion).OfType<int>().Distinct().Order());

    [Theory]
    [MemberData(nameof(VersionExamples))]
    public void Example_Should_TargetTheFirstSdkWithItsCSharp(string id)
    {
        var example = ExampleScripts.All.Single(e => e.Id == id);
        var version = CSharpVersion(example)!.Value;

        // C# N is the default of .NET N - 4; C# 9 (.NET 5) runs on .NET 6, the oldest .NET Invoklet runs scripts on.
        Assert.Equal($"net{Math.Max(version - 4, 6)}.0", Parse(example).FrontMatter.TargetSdk.ToString());
    }

    [Theory]
    [MemberData(nameof(VersionExamples))]
    public void Example_Should_UseNoNewerSyntaxThanItsCSharpVersion(string id)
    {
        var example = ExampleScripts.All.Single(e => e.Id == id);
        var language = Enum.Parse<LanguageVersion>($"CSharp{CSharpVersion(example)}");

        var tree = CSharpSyntaxTree.ParseText(Parse(example).RunCode, new CSharpParseOptions(language),
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.DoesNotContain(tree.GetDiagnostics(TestContext.Current.CancellationToken), d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error);
    }

    // On the SDK the app would pick for it: its targetSdk, else the newest one (the app then warns that targetSdk is missing).
    [Theory]
    [MemberData(nameof(VersionExamples))]
    public async Task Example_Should_RunWithoutErrors(string id)
    {
        var example = ExampleScripts.All.Single(e => e.Id == id);
        var document = Parse(example);
        var sdk = TargetSdkResolver.Resolve(new DotnetSdkProvider().Get(), document.FrontMatter.TargetSdk);
        if (sdk is null) return;
        TestContext.Current.TestOutputHelper?.WriteLine($"{example.Folder}/{id}: targetSdk {document.FrontMatter.TargetSdk}, ran on {sdk.Description}");
        var outputDir = Directory.CreateTempSubdirectory("Invoklet-csharp-example").FullName;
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

    private static int? CSharpVersion(ExampleScript example) =>
        example.Folder.StartsWith("csharp/csharp-", StringComparison.Ordinal)
        && int.TryParse(example.Folder["csharp/csharp-".Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var version)
            ? version
            : null;

    private static MdRunDocument Parse(ExampleScript example) =>
        Assert.IsType<MdRunDocument>(MdRunParser.Parse(example.Text).Document);
}
