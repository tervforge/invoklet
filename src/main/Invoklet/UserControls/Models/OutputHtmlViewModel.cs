using System.Text;
using ReactiveUI;

namespace Invoklet.UserControls.Models;

// Backs OutputHtmlView the same way FileTreeViewModel backs FileTreeView — the view binds to this
// instead of being pushed a fully-assembled HTML string imperatively. Css and Content are separate
// (rather than one "SetContent(css, content)" call) because they change at wildly different rates:
// Css only once at startup and again on a theme switch, Content on every single line of script
// output — collapsing them into one call meant every write site had to pass the (almost always
// unchanged) Css back in just to satisfy the method signature.
public class OutputHtmlViewModel : ReactiveObject
{
    public string Css
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = "";

    // A script dumping thousands of lines used to call `Content += line` once per
    // line — each `+=` copies the ENTIRE accumulated string so far, making total cost O(n²) in the
    // number of lines. Backed by a StringBuilder instead; Append below is amortized O(1) per call,
    // same as the accumulation pattern it replaces was meant to look like at the call site.
    internal const int ContentLimit = 2_000_000;
    private const string LimitNotice = "\n<div class=\"out\">Some Results were omitted because the output limit was reached.</div>";
    private StringBuilder _content = new();
    private bool _limitReached;

    // Read-only from the outside — mutate via Append/Replace/Clear, not direct assignment, so every
    // write actually goes through the StringBuilder above instead of silently reintroducing the
    // O(n²) concatenation this type exists to avoid. OutputHtmlView deliberately does NOT observe
    // this property reactively (that would call the ToString() below on every single Append) — it
    // subscribes to the raw PropertyChanged event instead and only reads Content once the already
    // -throttled apply actually runs.
    public string Content => _content.ToString();

    internal bool HasContent => _content.Length > 0;

    public bool Append(string html)
    {
        if (!CanKeep(html.Length, _content.Length)) return false;
        _content.Append(html);
        this.RaisePropertyChanged(nameof(Content));
        return true;
    }

    internal bool Restore(string html)
    {
        _limitReached = html.Contains(LimitNotice, StringComparison.Ordinal) && html.Length <= ContentLimit;
        return Append(html);
    }

    public bool Replace(string oldValue, string newValue)
    {
        if (oldValue.Length == 0 || !CanKeep(newValue.Length, _content.Length - oldValue.Length))
            return false;

        var content = Content;
        var start = content.IndexOf(oldValue, StringComparison.Ordinal);
        if (start < 0) return false;

        var updated = new StringBuilder(content.Length - oldValue.Length + newValue.Length);
        updated.Append(content.AsSpan(0, start));
        updated.Append(newValue);
        updated.Append(content.AsSpan(start + oldValue.Length));
        _content = updated;
        this.RaisePropertyChanged(nameof(Content));
        return true;
    }

    private bool CanKeep(int length, int retained)
    {
        var reserved = _limitReached ? 0 : LimitNotice.Length;
        if (length <= ContentLimit - reserved - retained) return true;
        if (!_limitReached)
        {
            _limitReached = true;
            _content.Append(LimitNotice);
            this.RaisePropertyChanged(nameof(Content));
        }
        return false;
    }

    public void Clear()
    {
        // StringBuilder.Clear keeps its capacity, which can outlive a large run or a spilled tab.
        _content = new();
        _limitReached = false;
        this.RaisePropertyChanged(nameof(Content));
    }
}
