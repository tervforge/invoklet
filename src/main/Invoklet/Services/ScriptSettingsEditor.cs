using Invoklet.Contracts;
using Invoklet.Contracts.Connections;
using Invoklet.Contracts.Models;
using Invoklet.Format.MdRun;

namespace Invoklet.Services;

/// <summary>What a tab does when its script's settings change.</summary>
internal interface IScriptSettingsView
{
    /// <summary>The settings of the open script; null for a tab without a .inv document.</summary>
    MdRunFrontMatter? FrontMatter { get; }

    /// <summary>The "latest (…)" entry of the SDK list, written as <c>latest</c> rather than its version.</summary>
    DotnetSdk? LatestSdk { get; }

    /// <summary>Rewrites the code for <paramref name="kind"/> where the language has a template for it.</summary>
    void ApplyKindTemplate(MdRunKind kind);

    void RefreshUsings();

    void RefreshArguments();

    void RefreshKind();

    /// <summary>The references and packages, and the text analysed again with them.</summary>
    void RefreshContext();

    /// <summary>Analyses the editor's text again.</summary>
    void Reanalyze();

    void ShowProjectInfo();

    /// <summary>The change is unsaved, like typed text, and the script is written if it has a file.</summary>
    void Commit();
}

/// <summary>
/// The edits of a script's settings from its tab: the kind, the target SDK, the argument set and the namespaces a code
/// fix adds. The settings are the source of truth; the toolbar only mirrors them, so a pick that matches them changes
/// nothing.
/// </summary>
internal sealed class ScriptSettingsEditor(IScriptSettingsView view, ConnectionDriverRegistry connectionDrivers)
{
    /// <summary>Adds the namespaces (compiled in as <c>global using</c>) instead of <c>using</c> lines in the code.</summary>
    public void AddUsings(IReadOnlyList<string> usings)
    {
        if (view.FrontMatter is not { } settings || !FrontMatterEdits.AddNamespaces(settings, usings)) return;
        view.RefreshUsings();
        view.Reanalyze();
        view.Commit();
    }

    public void ChangeKind(string? kind)
    {
        if (view.FrontMatter is not { } settings || !Enum.TryParse(kind, out MdRunKind parsed) || settings.Kind == parsed) return;
        settings.Kind = parsed;
        view.ApplyKindTemplate(parsed);
        view.RefreshKind();
        view.ShowProjectInfo();
        view.Reanalyze();
        view.Commit();
    }

    public void ChangeSdk(DotnetSdk? sdk)
    {
        if (sdk is null || view.FrontMatter is not { } settings) return;
        var target = ReferenceEquals(sdk, view.LatestSdk) ? TargetSdk.Default : TargetSdkResolver.ToTarget(sdk);
        if (target == settings.TargetSdk) return;
        // A connection's packages follow the framework (EF Core 8 on net8.0): left as they were, the script wouldn't restore.
        var retargeted = ConnectionPackages.Retarget(settings.Connections, connectionDrivers, settings.Packages,
            settings.TargetSdk.ToString(), target.ToString());
        foreach (var (id, version) in retargeted) settings.Packages[id] = new Package(version);
        settings.TargetSdk = target;
        if (retargeted.Count > 0) view.RefreshContext();
        view.ShowProjectInfo();
        view.Commit();
    }

    /// <summary>"Defaults" is the arguments without a named set.</summary>
    public void ChangeArgumentSet(string? choice)
    {
        if (choice is null || view.FrontMatter is not { } settings) return;
        var selected = choice == "Defaults" ? null : choice;
        if (settings.SelectedArgumentSet == selected) return;
        settings.SelectedArgumentSet = selected;
        view.RefreshArguments();
        view.Commit();
    }
}
