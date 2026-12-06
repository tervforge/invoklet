using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.RegularExpressions;
using Invoklet.Contracts.Connections;

namespace Invoklet.Windows.Models;

public sealed class ConnectionResourceViewModel(string name, string kind, string details = "")
{
    // A column or a key says what it is in the tree itself; a table or a service is only a name there.
    public bool ShowsDetailsInTree => Kind is "Column" or "Foreign key" or "Method" or "Parameter" or "Request body" or "Response" or "Property";
    public string Name { get; } = name;
    public string Kind { get; } = kind;
    public string Details { get; } = details;
    public ObservableCollection<ConnectionResourceViewModel> Children { get; } = [];

    /// <summary>The generated source this resource is declared in and its 1-based line, for Assembly Explorer; null when there is none.</summary>
    public (string Text, int Line)? Source { get; init; }
}

public sealed record ConnectionResourceDetail(string Name, string Value);

// The resource tree of the Connections window, read from a driver's saved contract: tables and columns of a database,
// services and methods of a gRPC connection (with the generated source they are declared in), operations and models of
// an OpenAPI one; any other driver shows its summary and generated files.
internal static class ConnectionResourceTree
{
    /// <summary>The resources a driver's saved contract describes, as tree nodes.</summary>
    /// <exception cref="JsonException">The contract data is damaged.</exception>
    public static List<ConnectionResourceViewModel> Build(string driverId, ConnectionSchema schema)
    {
        var resources = new List<ConnectionResourceViewModel>();
        using var data = JsonDocument.Parse(schema.Data);
        if (driverId.ToLowerInvariant() is "sqlite" or "postgres" or "sqlserver" && data.RootElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var table in data.RootElement.EnumerateArray())
            {
                var name = ReadString(table, "Name") ?? "(unnamed table)";
                // A server's tables live in schemas (public.orders); a SQLite file has none.
                if (ReadString(table, "Schema") is { Length: > 0 } schemaName) name = schemaName + "." + name;
                var isView = ReadBoolean(table, "IsView");
                var node = new ConnectionResourceViewModel(name, isView ? "View" : "Table",
                    isView ? "Database view" : "Database table");
                if (table.TryGetProperty("Columns", out var columns) && columns.ValueKind == JsonValueKind.Array)
                {
                    foreach (var column in columns.EnumerateArray())
                    {
                        var columnName = ReadString(column, "Name") ?? "(unnamed column)";
                        var type = ReadString(column, "Type") ?? "";
                        var nullable = !ReadBoolean(column, "NotNull");
                        var primaryKey = ReadInt(column, "PrimaryKey") > 0;
                        node.Children.Add(new ConnectionResourceViewModel(columnName, "Column",
                            string.Join(" · ", new[] { type.Length == 0 ? "no type" : type, nullable ? "nullable" : "not null", primaryKey ? "primary key" : "" }.Where(s => s.Length > 0))));
                    }
                }
                if (table.TryGetProperty("ForeignKeys", out var keys) && keys.ValueKind == JsonValueKind.Array)
                {
                    foreach (var key in keys.EnumerateArray())
                    {
                        var from = ReadStrings(key, "Columns");
                        var to = ReadStrings(key, "ReferencedColumns");
                        node.Children.Add(new ConnectionResourceViewModel(string.Join(", ", from), "Foreign key",
                            $"→ {ReadString(key, "Table")}" + (to.Count == 0 ? "" : $" ({string.Join(", ", to)})")));
                    }
                }
                resources.Add(node);
            }
        }
        else if (driverId.Equals("grpc", StringComparison.OrdinalIgnoreCase) && data.RootElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var service in data.RootElement.EnumerateArray())
            {
                var name = ReadString(service, "Service") ?? "(unnamed service)";
                var property = ReadString(service, "Property") ?? "";
                var clientType = ReadString(service, "ClientType") ?? "";
                var client = ClientSource(schema.Files, clientType);
                var node = new ConnectionResourceViewModel(name, "gRPC service", "Client: Connections." + property)
                {
                    Source = client is { } c ? (c.Text, LineAt(c.Text, c.At)) : null,
                };
                if (service.TryGetProperty("Methods", out var methods) && methods.ValueKind == JsonValueKind.Array)
                {
                    foreach (var method in methods.EnumerateArray())
                    {
                        var kind = (ReadBoolean(method, "ClientStreaming"), ReadBoolean(method, "ServerStreaming")) switch
                        {
                            (false, false) => "unary",
                            (false, true) => "server streaming",
                            (true, false) => "client streaming",
                            _ => "bidirectional streaming",
                        };
                        var methodName = ReadString(method, "Name") ?? "(unnamed method)";
                        var input = ReadString(method, "Input");
                        var output = ReadString(method, "Output");
                        var methodNode = new ConnectionResourceViewModel(methodName, "Method", $"{ShortName(input)} → {ShortName(output)} · {kind}")
                        {
                            Source = client is { } owner && Regex.Match(owner.Text[owner.At..], $@"\b{Regex.Escape(methodName)}\(") is { Success: true } m
                                ? (owner.Text, LineAt(owner.Text, owner.At + m.Index)) : null,
                        };
                        foreach (var (message, role) in new[] { (input, "Request message"), (output, "Response message") })
                            if (message is not null)
                                methodNode.Children.Add(new ConnectionResourceViewModel(ShortName(message), role, message)
                                {
                                    Source = MessageSource(schema.Files, ShortName(message), clientType),
                                });
                        node.Children.Add(methodNode);
                    }
                }
                node.Children.Add(new ConnectionResourceViewModel(property, "Client property", clientType));
                resources.Add(node);
            }
            foreach (var file in schema.Files)
                resources.Add(new ConnectionResourceViewModel(file.Name, "Generated protobuf type", "Generated C# source") { Source = (file.Text, 1) });
        }
        else if (driverId.Equals("openapi", StringComparison.OrdinalIgnoreCase) && data.RootElement.ValueKind == JsonValueKind.Object
                 && data.RootElement.TryGetProperty("Operations", out var operations) && operations.ValueKind == JsonValueKind.Array)
        {
            var groups = new Dictionary<string, ConnectionResourceViewModel>(StringComparer.Ordinal);
            foreach (var operation in operations.EnumerateArray())
            {
                var tag = ReadString(operation, "Tag") ?? "Operations";
                if (!groups.TryGetValue(tag, out var group))
                    resources.Add(groups[tag] = new ConnectionResourceViewModel(tag, "Group", "Operations with this tag"));
                var node = new ConnectionResourceViewModel($"{ReadString(operation, "Method")} {ReadString(operation, "Path")}", "Operation",
                    ReadString(operation, "Summary") ?? ReadString(operation, "OperationId") ?? "");
                if (operation.TryGetProperty("Parameters", out var parameters) && parameters.ValueKind == JsonValueKind.Array)
                    foreach (var parameter in parameters.EnumerateArray())
                        node.Children.Add(new ConnectionResourceViewModel(ReadString(parameter, "Name") ?? "(unnamed)", "Parameter",
                            $"{ReadString(parameter, "In")} · {ReadString(parameter, "Type")}" + (ReadBoolean(parameter, "Required") ? " · required" : "")));
                if (ReadString(operation, "RequestBody") is { } body) node.Children.Add(new ConnectionResourceViewModel("Body", "Request body", body));
                foreach (var response in ReadStrings(operation, "Responses"))
                    node.Children.Add(new ConnectionResourceViewModel(response.Split(':')[0], "Response", response.Contains(':') ? response[(response.IndexOf(':') + 1)..].Trim() : ""));
                (groups.TryGetValue(tag, out var owner) ? owner : resources[^1]).Children.Add(node);
            }
            if (data.RootElement.TryGetProperty("Models", out var models) && models.ValueKind == JsonValueKind.Array && models.GetArrayLength() > 0)
            {
                var group = new ConnectionResourceViewModel("Models", "Group", "Types of the API's requests and answers");
                foreach (var model in models.EnumerateArray())
                {
                    var node = new ConnectionResourceViewModel(ReadString(model, "Name") ?? "(unnamed)", "Model", ReadString(model, "AliasOf") is { } alias ? "= " + alias : "");
                    if (model.TryGetProperty("Properties", out var properties) && properties.ValueKind == JsonValueKind.Array)
                        foreach (var property in properties.EnumerateArray())
                            node.Children.Add(new ConnectionResourceViewModel(ReadString(property, "Name") ?? "(unnamed)", "Property",
                                (ReadString(property, "Type") ?? "any") + (ReadBoolean(property, "Required") ? " · required" : "")));
                    group.Children.Add(node);
                }
                resources.Add(group);
            }
        }
        else
        {
            resources.Add(new ConnectionResourceViewModel("Connection contract", "Resources", schema.Summary));
            foreach (var file in schema.Files)
                resources.Add(new ConnectionResourceViewModel(file.Name, "Generated type", "Generated C# source"));
        }
        return resources;
    }

    // The client class protoc wrote for a service, by its full name ("global::Ns.Service.ServiceClient"): in the file
    // with its namespace, inside the service's static class, so that a same-named client of another package or a
    // message whose name starts the same is not taken for it. At is where the client's declaration starts.
    private static (string Text, int At)? ClientSource(IEnumerable<GeneratedSourceFile> files, string clientType)
    {
        var parts = clientType.Replace("global::", "", StringComparison.Ordinal).Split('.');
        if (parts.Length < 2) return null;
        var ns = string.Join('.', parts[..^2]);
        foreach (var file in files)
        {
            if (ns.Length > 0 && !Regex.IsMatch(file.Text, $@"\bnamespace {Regex.Escape(ns)}\s*[{{;]")) continue;
            var service = Regex.Match(file.Text, $@"\bclass {Regex.Escape(parts[^2])}\b");
            if (!service.Success) continue;
            var client = new Regex($@"\bclass {Regex.Escape(parts[^1])}\b").Match(file.Text, service.Index);
            if (client.Success) return (file.Text, client.Index);
        }
        return null;
    }

    // The class protoc wrote for a message, by its short name: in a file of the client's namespace first, as a service's
    // messages usually share its package. Null for a message of another library (google.protobuf.Empty, say).
    private static (string Text, int Line)? MessageSource(IReadOnlyList<GeneratedSourceFile> files, string name, string clientType)
    {
        var parts = clientType.Replace("global::", "", StringComparison.Ordinal).Split('.');
        var ns = parts.Length > 2 ? string.Join('.', parts[..^2]) : "";
        var declaration = new Regex($@"\bclass {Regex.Escape(name)} : pb::IMessage<{Regex.Escape(name)}>");
        foreach (var file in files.OrderBy(f => ns.Length > 0 && Regex.IsMatch(f.Text, $@"\bnamespace {Regex.Escape(ns)}\s*[{{;]") ? 0 : 1))
            if (declaration.Match(file.Text) is { Success: true } match) return (file.Text, LineAt(file.Text, match.Index));
        return null;
    }

    private static int LineAt(string text, int offset) => 1 + text.AsSpan(0, offset).Count('\n');

    private static string? ReadString(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    private static string ShortName(string? fullName) => fullName is null ? "?" : fullName[(fullName.LastIndexOf('.') + 1)..];
    private static List<string> ReadStrings(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Array
            ? [.. value.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!)] : [];
    private static bool ReadBoolean(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.True;
    private static int ReadInt(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.TryGetInt32(out var result) ? result : 0;
}
