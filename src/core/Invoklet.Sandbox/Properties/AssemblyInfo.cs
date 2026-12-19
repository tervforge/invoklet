using System.Runtime.CompilerServices;

// The path normalizer and its link resolver are internal; their tests live beside the module's other tests.
[assembly: InternalsVisibleTo("Invoklet.Sandbox.Tests")]
// Lets the tests mock the internal seams with Moq.
[assembly: InternalsVisibleTo("DynamicProxyGenAssembly2")]
