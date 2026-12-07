using Invoklet.Contracts.Debugging;
using Invoklet.Debug.Protocol;

namespace Invoklet.Debug;

public sealed class DapVariableInfo : IVariableInfo
{
    public required string Name { get; init; }
    public required string Value { get; init; }
    public required string TypeName { get; init; }
    public bool HasChildren { get; init; }
    public int VariablesReference { get; init; }
    public IReadOnlyList<IVariableInfo> Children { get; init; } = [];

    internal static DapVariableInfo From(Variable v) => new()
    {
        Name = v.name ?? "",
        Value = v.value ?? "",
        TypeName = v.type ?? "",
        HasChildren = v.variablesReference > 0,
        VariablesReference = v.variablesReference,
    };

    /// <summary>The row that names a scope when a frame shows more than one.</summary>
    internal static DapVariableInfo ScopeHeader(string? scope) => new() { Name = $"── {scope} ──", Value = "", TypeName = "" };
}
