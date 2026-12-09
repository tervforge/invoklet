using Avalonia.Media;
using Invoklet.Languages.DotnetCommon;
using Invoklet.Windows.Models;

namespace Invoklet.Windows;

// The rows of the assembly explorer's tree and result lists: their icon, colour and access overlays, and the names of the
// analyses a row offers.
internal static class AssemblyTreeNodes
{
    // One palette for every theme: icons sit straight on the panel background, and each colour keeps a
    // WCAG non-text contrast of at least 3:1 against all eight themes' panel backgrounds (#20242B ...
    // #F6F3EE) — checked by AssemblyExplorerWindowTests, so a new theme or colour can't silently fail it.
    public static readonly IReadOnlyDictionary<AssemblyNodeKind, (string IconKey, Color Color)> KindIcons =
        new Dictionary<AssemblyNodeKind, (string, Color)>
        {
            [AssemblyNodeKind.Namespace] = ("Namespace", Color.FromRgb(0x86, 0x86, 0x86)),
            [AssemblyNodeKind.Class] = ("Type", Color.FromRgb(0xC2, 0x7C, 0x0E)),
            [AssemblyNodeKind.Struct] = ("Type", Color.FromRgb(0x2F, 0x86, 0xD6)),
            [AssemblyNodeKind.Interface] = ("Interface", Color.FromRgb(0x2E, 0x8B, 0xC0)),
            [AssemblyNodeKind.Enum] = ("Enum", Color.FromRgb(0xC2, 0x7C, 0x0E)),
            [AssemblyNodeKind.Delegate] = ("Delegate", Color.FromRgb(0x90, 0x61, 0xD6)),
            [AssemblyNodeKind.Field] = ("Field", Color.FromRgb(0x3D, 0x8A, 0xC7)),
            [AssemblyNodeKind.Property] = ("Property", Color.FromRgb(0x86, 0x86, 0x86)),
            [AssemblyNodeKind.Event] = ("Event", Color.FromRgb(0xD0, 0x76, 0x0B)),
            [AssemblyNodeKind.Constructor] = ("Member", Color.FromRgb(0x7F, 0x6B, 0xD8)),
            [AssemblyNodeKind.Method] = ("Member", Color.FromRgb(0x90, 0x61, 0xD6)),
            [AssemblyNodeKind.BaseTypes] = ("BaseTypes", Color.FromRgb(0x86, 0x86, 0x86)),
            [AssemblyNodeKind.DerivedTypes] = ("DerivedTypes", Color.FromRgb(0x86, 0x86, 0x86)),
            [AssemblyNodeKind.Assembly] = ("Assembly", Color.FromRgb(0x7F, 0x6B, 0xD8)),
            [AssemblyNodeKind.References] = ("References", Color.FromRgb(0x86, 0x86, 0x86)),
            [AssemblyNodeKind.Reference] = ("Assembly", Color.FromRgb(0x86, 0x86, 0x86)),
            [AssemblyNodeKind.Resources] = ("References", Color.FromRgb(0x86, 0x86, 0x86)),
            [AssemblyNodeKind.Resource] = ("Resource", Color.FromRgb(0x86, 0x86, 0x86)),
        };

    public static AssemblyTreeNode Create(
        AssemblyNodeKind kind, string text, AssemblyAccess access = AssemblyAccess.Public,
        bool isStatic = false, bool isAbstract = false, string? assemblyPath = null,
        AssemblyTypeEntry? type = null, AssemblyMemberEntry? member = null, string? location = null,
        AssemblyReferenceEntry? reference = null, bool isUnavailable = false, AssemblyResourceEntry? resource = null)
    {
        var (iconKey, color) = KindIcons[kind];
        var accessKey = access switch
        {
            AssemblyAccess.Private or AssemblyAccess.PrivateProtected => "Private",
            AssemblyAccess.Protected or AssemblyAccess.ProtectedInternal => "Protected",
            AssemblyAccess.Internal => "Internal",
            _ => null,
        };
        var icons = new AssemblyTreeNodeIcons(
            "AsmIcon." + iconKey,
            new SolidColorBrush(color),
            accessKey is null ? null : "AsmOverlay." + accessKey,
            isStatic ? "AsmOverlay.Static" : null);
        return new AssemblyTreeNode(
            kind, text, access, icons, isStatic, isAbstract, assemblyPath, type, member, location, reference,
            isUnavailable, resource);
    }

    // A search or analysis hit, with where it is declared.
    public static AssemblyTreeNode ForHit(AssemblySearchEntry hit, string location) =>
        Create(hit.Kind, hit.Text, hit.Member?.Access ?? hit.Type.Access,
            hit.Member?.IsStatic ?? hit.Type.IsStatic, hit.Member?.IsAbstract ?? hit.Type.IsAbstract,
            hit.AssemblyPath, hit.Type, hit.Member, location);

    public static string AnalysisLabel(AnalysisKind kind) => kind switch
    {
        AnalysisKind.UsedBy => "Used By",
        AnalysisKind.Uses => "Uses",
        AnalysisKind.ReadBy => "Read By",
        AnalysisKind.AssignedBy => "Assigned By",
        AnalysisKind.InstantiatedBy => "Instantiated By",
        AnalysisKind.OverriddenBy => "Overridden By",
        AnalysisKind.ImplementedBy => "Implemented By",
        AnalysisKind.ExposedBy => "Exposed By",
        _ => kind.ToString(),
    };
}
