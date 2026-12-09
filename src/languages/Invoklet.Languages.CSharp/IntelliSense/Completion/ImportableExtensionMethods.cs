using System.Collections.Concurrent;
using Microsoft.CodeAnalysis;
using static Invoklet.Languages.CSharp.IntelliSense.Completion.ImportableTypes;

namespace Invoklet.Languages.CSharp.IntelliSense.Completion;

/// <summary>The extension methods of the referenced assemblies that apply to a receiver but whose namespace is not imported
/// yet: accepting one adds its using, the way an importable type does.</summary>
internal static class ImportableExtensionMethods
{
    // The type a method extends, by metadata name of its definition; null when it extends a type parameter or something
    // else that cannot be told by name (an array, a tuple), which is then tried on every receiver.
    internal readonly record struct Entry(string Name, string ContainingType, string Namespace, string? Receiver);

    private static readonly ConcurrentDictionary<MetadataReference, IReadOnlyList<Entry>> _indexCache = new();

    /// <param name="visibleTypes">The static classes whose extension methods are in scope already.</param>
    internal static IEnumerable<IMethodSymbol> Find(Compilation compilation, ITypeSymbol receiver, HashSet<INamedTypeSymbol> visibleTypes)
    {
        var receiverNames = ReceiverNames(receiver);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var reference in compilation.References)
        {
            if (compilation.GetAssemblyOrModuleSymbol(reference) is not IAssemblySymbol assembly) continue;
            foreach (var entry in Index(assembly, reference))
            {
                if (entry.Receiver is not null && !receiverNames.Contains(entry.Receiver)) continue;
                if (!seen.Add(entry.ContainingType + "." + entry.Name)) continue;
                if (assembly.GetTypeByMetadataName(entry.ContainingType) is not { } type || visibleTypes.Contains(type)) continue;
                if (IsHiddenFromEditor(type)) continue;

                foreach (var method in type.GetMembers(entry.Name).OfType<IMethodSymbol>())
                {
                    if (!method.IsExtensionMethod || IsHiddenFromEditor(method)) continue;
                    if (method.ReduceExtensionMethod(receiver) is { } reduced) yield return reduced;
                }
            }
        }
    }

    private static HashSet<string> ReceiverNames(ITypeSymbol receiver)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        for (var type = receiver; type is not null; type = type.BaseType)
            if (type is INamedTypeSymbol named) names.Add(GetFullMetadataName(named.OriginalDefinition));
        foreach (var named in receiver.AllInterfaces) names.Add(GetFullMetadataName(named.OriginalDefinition));
        if (receiver is IArrayTypeSymbol) names.Add("System.Array");
        return names;
    }

    // Built once per reference, as the type index is: a reference is immutable, and symbols are not reused across compilations.
    internal static IReadOnlyList<Entry> Index(IAssemblySymbol assembly, MetadataReference reference) =>
        _indexCache.GetOrAdd(reference, _ => [.. EnumerateNamespaceTypes(assembly.GlobalNamespace)
            .Where(type => type is { IsStatic: true, MightContainExtensionMethods: true } && !type.ContainingNamespace.IsGlobalNamespace)
            .SelectMany(type => type.GetMembers().OfType<IMethodSymbol>()
                .Where(method => method is { IsExtensionMethod: true, DeclaredAccessibility: Accessibility.Public })
                .Select(method => new Entry(method.Name, GetFullMetadataName(type), type.ContainingNamespace.ToDisplayString(),
                    method.Parameters[0].Type is INamedTypeSymbol extended ? GetFullMetadataName(extended.OriginalDefinition) : null)))
            .Distinct()]);
}
