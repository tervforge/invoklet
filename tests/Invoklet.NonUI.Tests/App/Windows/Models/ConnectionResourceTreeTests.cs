using Invoklet.Contracts.Connections;
using Invoklet.Windows.Models;
using Xunit;

namespace Invoklet.NonUI.Tests.App.Windows.Models;

[Trait("Platform", "Independent")]
public sealed class ConnectionResourceTreeTests
{
    [Fact]
    public void Build_DatabaseTable_ListsItsColumnsAndForeignKeys()
    {
        // Arrange
        var schema = new ConnectionSchema("1 table", [], """
            [{ "Schema": "public", "Name": "orders",
               "Columns": [{ "Name": "id", "Type": "integer", "NotNull": true, "PrimaryKey": 1 }],
               "ForeignKeys": [{ "Columns": ["customer_id"], "Table": "customers", "ReferencedColumns": ["id"] }] }]
            """);

        // Act
        var resources = ConnectionResourceTree.Build("postgres", schema);

        // Assert
        var table = Assert.Single(resources);
        Assert.Equal(("public.orders", "Table"), (table.Name, table.Kind));
        Assert.Collection(table.Children,
            column => Assert.Equal(("id", "Column", "integer · not null · primary key"), (column.Name, column.Kind, column.Details)),
            key => Assert.Equal(("customer_id", "Foreign key", "→ customers (id)"), (key.Name, key.Kind, key.Details)));
    }

    [Fact]
    public void Build_OpenApiOperations_GroupsThemByTagAndAddsTheModels()
    {
        // Arrange
        var schema = new ConnectionSchema("2 operations", [], """
            { "Operations": [
                { "Tag": "pets", "Method": "GET", "Path": "/pets", "Summary": "List pets", "Responses": ["200: Pet[]"] },
                { "Tag": "pets", "Method": "POST", "Path": "/pets", "RequestBody": "Pet" } ],
              "Models": [{ "Name": "Pet", "Properties": [{ "Name": "name", "Type": "string", "Required": true }] }] }
            """);

        // Act
        var resources = ConnectionResourceTree.Build("openapi", schema);

        // Assert
        Assert.Equal(["pets", "Models"], resources.Select(r => r.Name));
        Assert.Equal(["GET /pets", "POST /pets"], resources[0].Children.Select(c => c.Name));
        Assert.Equal(("200", "Response", "Pet[]"), (resources[0].Children[0].Children[0].Name,
            resources[0].Children[0].Children[0].Kind, resources[0].Children[0].Children[0].Details));
        Assert.Equal("string · required", Assert.Single(Assert.Single(resources[1].Children).Children).Details);
    }

    [Fact]
    public void Build_DriverWithoutATree_ShowsTheSummaryAndGeneratedFiles()
    {
        // Arrange
        var schema = new ConnectionSchema("A contract", [new GeneratedSourceFile("Client.cs", "class Client {}")], "{}");

        // Act
        var resources = ConnectionResourceTree.Build("http", schema);

        // Assert
        Assert.Equal([("Connection contract", "A contract"), ("Client.cs", "Generated C# source")],
            resources.Select(r => (r.Name, r.Details)));
    }
}
