using System.Text.RegularExpressions;
using Xunit;

namespace Invoklet.Runtime.Tests;

// C# 15 unions: Dump shows the case a union holds, not the struct that carries it.
[Trait("Platform", "Independent")]
public class DumpRendererUnionTests
{
    public sealed record Cat(string Name);

    public sealed record Dog(int Age);

    public union Pet(Cat, Dog);

    public union Box(Pet, string);

    // Every dump numbers its nodes afresh; the numbers are left out of the comparison.
    private static string Rendered(object? value, string? label) =>
        Regex.Replace(DumpRenderer.Render(value, label), "data-dp-node=\"[^\"]*\"", "");

    [Fact]
    public void Render_AUnion_ShowsItsCaseLikeTheCaseAlone()
    {
        Pet pet = new Dog(7);

        Assert.Equal(Rendered(new Dog(7), null), Rendered(pet, null));
    }

    [Fact]
    public void Render_AUnionHoldingAUnion_ShowsTheInnerCase()
    {
        Box box = (Pet)new Cat("Tom");

        Assert.Equal(Rendered(new Cat("Tom"), null), Rendered(box, null));
    }

    [Fact]
    public void Render_AUnionOfAPrimitive_ShowsThePrimitive()
    {
        Box box = "text";

        Assert.Equal(Rendered("text", null), Rendered(box, null));
    }

    [Fact]
    public void Render_AUnionWithoutACase_ShowsNull()
    {
        Pet pet = default;

        var result = Rendered(pet, null);

        Assert.Contains("dp-null", result);
    }

    [Fact]
    public void Render_UnionsInAList_ShowTheirCases()
    {
        var pets = new List<Pet> { new Cat("Tom"), new Cat("Felix"), default };

        Assert.Equal(Rendered(new List<Cat?> { new("Tom"), new("Felix"), null }, null), Rendered(pets, null).Replace("List&lt;Pet&gt;", "List&lt;Cat&gt;"));
    }

    [Fact]
    public void Render_UnionsOfDifferentCasesInAList_ShowEachCaseWithItsOwnMembers()
    {
        var result = Rendered(new List<Pet> { new Cat("Tom"), new Dog(7) }, null);

        Assert.Contains("Name", result);
        Assert.Contains("Age", result);
        Assert.DoesNotContain("dp-error", result);
    }

    [Fact]
    public void Render_AUnionInAnObject_ShowsTheCaseAsTheMember()
    {
        Assert.Equal(Rendered(new { Pet = new Cat("Tom") }, null), Rendered(new { Pet = (Pet)new Cat("Tom") }, null));
    }
}
