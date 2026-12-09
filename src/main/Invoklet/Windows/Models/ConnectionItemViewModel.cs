using System.Collections.ObjectModel;
using System.Reactive;
using Invoklet.Contracts.Connections;
using Invoklet.Format.MdRun;
using Invoklet.Secrets;
using Invoklet.Services.Connections;
using Invoklet.Shared;
using ReactiveUI;

namespace Invoklet.Windows.Models;

// One name and text of a map parameter, such as an HTTP header.
public sealed class ConnectionMapRowViewModel : ReactiveObject
{
    internal event Action? Edited;

    public IReadOnlyList<string> SecretNames { get; }

    public string Name
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value ?? "");
            this.RaisePropertyChanged(nameof(NameFieldLabel));
            this.RaisePropertyChanged(nameof(ValueFieldLabel));
            this.RaisePropertyChanged(nameof(InsertSecretLabel));
            this.RaisePropertyChanged(nameof(RemoveRowLabel));
            this.RaisePropertyChanged(nameof(NameError));
            this.RaisePropertyChanged(nameof(HasNameError));
            Edited?.Invoke();
        }
    } = "";

    public string Value
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value ?? "");
            this.RaisePropertyChanged(nameof(NameError));
            this.RaisePropertyChanged(nameof(HasNameError));
            Edited?.Invoke();
        }
    } = "";

    // A value without a name would be dropped on save, so the row says what to do about it, right where it is.
    internal bool HasValueButNoName => Name.Trim().Length == 0 && Value.Trim().Length > 0;
    public bool HasNameError => HasValueButNoName;
    public string? NameError => HasValueButNoName ? "Give this row a name, or remove it." : null;

    // Picking a secret appends its placeholder to the value; the picker then shows nothing again.
    public string? SecretToInsert
    {
        get => null;
        set
        {
            if (value is null) return;
            Value += $"${{secret:{value}}}";
            this.RaisePropertyChanged();
        }
    }

    public bool HasSecrets => SecretNames.Count > 0;

    public string NameFieldLabel => $"{_fieldLabel} name: {Name}";
    public string ValueFieldLabel => $"Value for {_fieldLabel} {Name}";
    public string InsertSecretLabel => $"Insert secret into {_fieldLabel} {Name}";
    public string RemoveRowLabel => $"Remove {_fieldLabel} {Name}";
    private readonly string _fieldLabel;

    internal ConnectionMapRowViewModel(IReadOnlyList<string> secretNames, string fieldLabel)
    {
        SecretNames = secretNames;
        _fieldLabel = fieldLabel;
    }
}

// One setting of a connection string shown as a field of its own; editing it rewrites only that setting in the whole text.
public sealed class ConnectionStringPartViewModel : ReactiveObject
{
    private readonly ConnectionFieldViewModel _field;

    public ConnectionStringPart Part { get; }
    public string Label => Part.Label;
    public string? Example => Part.Example;
    public IReadOnlyList<string> SecretNames => _field.SecretNames;
    public bool CanInsertSecret => Part.IsSecret && SecretNames.Count > 0;

    /// <summary>Whether the chosen way of signing in uses this field.</summary>
    public bool IsVisible
    {
        get;
        internal set => this.RaiseAndSetIfChanged(ref field, value);
    } = true;

    public string Value
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value ?? "");
            _field.WritePart(Part, field);
        }
    } = "";

    public string? SecretToInsert
    {
        get => null;
        set
        {
            if (value is null) return;
            Value += $"${{secret:{value}}}";
            this.RaisePropertyChanged();
        }
    }

    internal ConnectionStringPartViewModel(ConnectionFieldViewModel field, ConnectionStringPart part)
    {
        _field = field;
        Part = part;
    }
}

// One parameter of the selected connection, edited the way its ConnectionParamType says.
public sealed class ConnectionFieldViewModel : ReactiveObject
{
    internal event Action? Edited;

    public ConnectionParam Param { get; }
    public IReadOnlyList<string> SecretNames { get; }

    public string Label => Param.Required ? Param.Label + " *" : Param.Label;
    public string AddRowLabel => $"Add {Param.Label.ToLowerInvariant()} row";
    public string? Description => Param.Description;
    public bool HasDescription => Param.Description is not null;
    public string? Example => Param.Example ?? Param.Default;
    public bool IsTextBox => Param.Type is ConnectionParamType.Text or ConnectionParamType.Number or ConnectionParamType.File;
    public bool IsConnectionString => Param.Type is ConnectionParamType.ConnectionString;

    // A connection string has its label in its own grid, beside the text, as its fields do.
    public bool ShowsLabelAbove => !IsBoolean && !IsConnectionString;

    /// <summary>For a connection string: the settings the driver shows as fields, above the whole text.</summary>
    public IReadOnlyList<ConnectionStringPartViewModel> Parts { get; }

    /// <summary>For a connection string: the ways of signing in to choose from, read back from the text.</summary>
    public IReadOnlyList<ConnectionAuthMode> AuthModes => Param.AuthModes ?? [];
    public bool HasAuthModes => IsConnectionString && AuthModes.Count > 0;

    public ConnectionAuthMode? SelectedAuthMode
    {
        get;
        set
        {
            if (value is null || value == field) return;
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(AuthHint));
            this.RaisePropertyChanged(nameof(HasAuthHint));
            ShowModeFields();
            if (_composing) return;
            // Choosing a way writes its settings and takes out the fields and settings of the others. The choice stands: a text that
            // would read as another way (a pgpass file without a file named) doesn't take it back.
            _composing = true;
            try
            {
                Text = ConnectionStringText.WithMode(Text, value, AuthModes, Param.Parts ?? []);
                foreach (var part in Parts) part.Value = ConnectionStringText.Read(Text, part.Part) ?? "";
            }
            finally { _composing = false; }
        }
    }

    public string? AuthHint => SelectedAuthMode?.Hint;
    public bool HasAuthHint => AuthHint is not null;

    private void ShowModeFields()
    {
        foreach (var part in Parts) part.IsVisible = SelectedAuthMode?.Shows(part.Part) ?? true;
    }
    public bool IsEndpoint => Param.Type is ConnectionParamType.Endpoint;
    public bool CanBrowse => Param.Type is ConnectionParamType.File;
    internal IConnectionDriver? FileCreator { get; init; }
    public bool CanCreateFile => CanBrowse && FileCreator?.CreatableFileParameterKey == Param.Key;
    public bool CanInsertSecret => Param.Type is ConnectionParamType.Text or ConnectionParamType.ConnectionString or ConnectionParamType.File && SecretNames.Count > 0;
    public bool IsBoolean => Param.Type is ConnectionParamType.Boolean;
    public bool IsMap => Param.Type is ConnectionParamType.Map;
    public bool IsList => Param.Type is ConnectionParamType.List;

    // Text and Number; for List, one item per line; for an Endpoint, the whole address as the file keeps it (https://host:port).
    public string Text
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value ?? "");
            if (IsEndpoint && !_composing) ReadEndpoint(field);
            if (IsConnectionString && !_composing) ReadParts(field);
            Edited?.Invoke();
        }
    } = "";

    private bool _composing;

    // The host and port the form shows, and the protocol as a checkbox; the file keeps them as one text.
    public string EndpointHost
    {
        get;
        set
        {
            var text = value ?? "";
            // A pasted address with a protocol sets the checkbox and shows only the host.
            if (text.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) { UseSsl = true; text = text[8..]; }
            else if (text.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) { UseSsl = false; text = text[7..]; }
            this.RaiseAndSetIfChanged(ref field, text);
            WriteEndpoint();
        }
    } = "";

    public bool UseSsl
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            WriteEndpoint();
        }
    } = true;

    private void WriteEndpoint()
    {
        if (_composing || !IsEndpoint) return;
        _composing = true;
        try { Text = EndpointHost.Trim().Length == 0 ? "" : (UseSsl ? "https://" : "http://") + EndpointHost.Trim(); }
        finally { _composing = false; }
    }

    // The whole text was edited (or loaded): the fields show what it now says.
    private void ReadParts(string text)
    {
        _composing = true;
        try
        {
            foreach (var part in Parts) part.Value = ConnectionStringText.Read(text, part.Part) ?? "";
            if (HasAuthModes) SelectedAuthMode = ConnectionStringText.Mode(text, AuthModes, Param.Parts ?? []);
        }
        finally { _composing = false; }
    }

    internal void WritePart(ConnectionStringPart part, string value)
    {
        if (_composing) return;
        _composing = true;
        try { Text = ConnectionStringText.Write(Text, part, value.Trim()); }
        finally { _composing = false; }
    }

    private void ReadEndpoint(string text)
    {
        _composing = true;
        try
        {
            var plain = text.StartsWith("http://", StringComparison.OrdinalIgnoreCase);
            UseSsl = !plain;
            EndpointHost = plain ? text[7..] : text.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? text[8..] : text;
        }
        finally { _composing = false; }
    }

    public bool BooleanValue
    {
        get;
        set { this.RaiseAndSetIfChanged(ref field, value); Edited?.Invoke(); }
    }

    public string? SecretToInsert
    {
        get => null;
        set
        {
            if (value is null) return;
            Text += $"${{secret:{value}}}";
            this.RaisePropertyChanged();
        }
    }

    public ObservableCollection<ConnectionMapRowViewModel> Rows { get; } = [];

    public ReactiveCommand<Unit, Unit> AddRowCommand { get; }
    public ReactiveCommand<ConnectionMapRowViewModel, Unit> RemoveRowCommand { get; }

    public ConnectionFieldViewModel(ConnectionParam param, MdRunValue? value, IReadOnlyList<string> secretNames)
    {
        Param = param;
        SecretNames = secretNames;
        Parts = param.Type is ConnectionParamType.ConnectionString
            ? [.. (param.Parts ?? []).Select(part => new ConnectionStringPartViewModel(this, part))]
            : [];
        AddRowCommand = ReactiveCommand.Create(() => AddRow("", ""));
        RemoveRowCommand = ReactiveCommand.Create<ConnectionMapRowViewModel>(row =>
        {
            Rows.Remove(row);
            Edited?.Invoke();
        });
        switch (param.Type)
        {
            case ConnectionParamType.Boolean:
                BooleanValue = string.Equals(value?.Text ?? param.Default, "true", StringComparison.OrdinalIgnoreCase);
                break;
            case ConnectionParamType.Map:
                foreach (var (name, text) in value?.Fields ?? []) AddRow(name, text.Text ?? "");
                break;
            case ConnectionParamType.List:
                Text = string.Join("\n", (value?.Items ?? []).Select(i => i.Text ?? ""));
                break;
            case ConnectionParamType.ConnectionString:
                // A new connection starts with the server's defaults, already in the text, instead of an empty field.
                Text = value?.Text ?? param.Default ?? "";
                break;
            default:
                Text = value?.Text ?? "";
                break;
        }
    }

    private void AddRow(string name, string value)
    {
        var row = new ConnectionMapRowViewModel(SecretNames, Param.Label) { Name = name, Value = value };
        row.Edited += () => Edited?.Invoke();
        Rows.Add(row);
        Edited?.Invoke();
    }

    // A row with a value but no name blocks saving until it is named or removed (and counts as an unsaved change).
    // A row with neither is a new, empty row and is ignored.
    internal bool HasUnnamedValue => IsMap && Rows.Any(r => r.HasValueButNoName);

    internal string? MapError
    {
        get
        {
            if (!IsMap) return null;
            if (HasUnnamedValue)
                return $"{Param.Label}: a row has a value but no name. Give it a name or remove the row.";
            return Rows.Where(r => r.Name.Trim().Length > 0)
                .GroupBy(r => r.Name.Trim(), StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1)
                ? $"{Param.Label}: names must be unique (letter case aside)." : null;
        }
    }

    // Null for nothing set (and for a switch left at its default), so the parameter isn't written.
    internal MdRunValue? ToValue() => Param.Type switch
    {
        ConnectionParamType.Boolean => BooleanValue == string.Equals(Param.Default, "true", StringComparison.OrdinalIgnoreCase)
            ? null : MdRunValue.Of(BooleanValue ? "true" : "false"),
        ConnectionParamType.Map => Rows.Any(r => r.Name.Trim().Length > 0)
            ? MdRunValue.Map(Rows.Where(r => r.Name.Trim().Length > 0).GroupBy(r => r.Name.Trim(), StringComparer.OrdinalIgnoreCase).Select(g => KeyValuePair.Create(g.First().Name.Trim(), MdRunValue.Of(g.First().Value))))
            : null,
        ConnectionParamType.List => Text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList() is { Count: > 0 } items
            ? MdRunValue.List(items.Select(MdRunValue.Of))
            : null,
        _ => Text.Trim().Length > 0 ? MdRunValue.Of(Text.Trim()) : null,
    };
}

// One connection of the list: its name, its driver and a field per parameter the driver defines.
// Parameters the driver doesn't define (or all of them, for a driver this Invoklet lacks) are kept
// unchanged and written back.
public sealed class ConnectionItemViewModel : ReactiveObject
{
    private readonly Dictionary<string, MdRunValue> _otherParams;
    private readonly Dictionary<string, MdRunValue>? _extra;

    internal event Action? Edited;

    public IConnectionDriver? Driver { get; }
    public string DriverId { get; }
    public string DriverName => Driver?.DisplayName ?? $"{DriverId} (not available in this Invoklet)";
    // The status is part of the name, so a screen reader hears a test in progress or its outcome as it changes.
    public string AccessibleName => TestSummary is { } status ? $"{Name}, {DriverName}, {status}" : $"{Name}, {DriverName}";
    public ObservableCollection<ConnectionFieldViewModel> Fields { get; } = [];

    public string Name
    {
        get;
        set { this.RaiseAndSetIfChanged(ref field, value ?? ""); this.RaisePropertyChanged(nameof(AccessibleName)); Edited?.Invoke(); }
    }

    // The name it has in the saved list (null until first saved), so a rename keeps its group.
    internal string? SavedName { get; set; }

    public string? KeptParamsNote => _otherParams.Count == 0 ? null
        : $"Also kept as written: {string.Join(", ", _otherParams.Keys)}.";

    public bool HasKeptParams => _otherParams.Count > 0;

    // The driver's view of the parameters; shown, but doesn't stop saving an unfinished connection.
    public string? Problems
    {
        get;
        private set { this.RaiseAndSetIfChanged(ref field, value); this.RaisePropertyChanged(nameof(HasProblems)); }
    }

    public bool HasProblems => Problems is not null;

    public string? TestResult
    {
        get;
        internal set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(TestSummary));
            this.RaisePropertyChanged(nameof(IsTestRunning));
            this.RaisePropertyChanged(nameof(TestPassed));
            this.RaisePropertyChanged(nameof(TestFailed));
            this.RaisePropertyChanged(nameof(TestMessage));
            this.RaisePropertyChanged(nameof(AccessibleName));
        }
    }

    // One line for the connection list, so a test in progress or its outcome stays visible when another
    // connection is selected. The details pane shows the full TestResult.
    public bool IsTestRunning => TestResult == "Testing…";
    public bool TestPassed => TestResult?.StartsWith("Success: ", StringComparison.Ordinal) == true && !TestResult.Contains("\nFailed: ", StringComparison.Ordinal);
    public bool TestFailed => TestResult is not null && !IsTestRunning && !TestPassed;
    public string IconKey => Invoklet.UserControls.Models.ConnectionNavigationNode.DriverIconKey(DriverId);

    // The answer without its "Success: " label: a passed test shows an icon and this line.
    public string? TestMessage => TestResult?.StartsWith("Success: ", StringComparison.Ordinal) == true ? TestResult["Success: ".Length..] : TestResult;

    public string? TestSummary => TestResult switch
    {
        null => null,
        "Testing…" => "Testing…",
        _ when TestResult.StartsWith("Success: ", StringComparison.Ordinal) => "Test succeeded",
        _ => "Test failed",
    };

    // Counts edits, so a test that was running while the connection changed can tell its answer is
    // about parameters no longer shown.
    internal int EditCount { get; private set; }

    internal ConnectionItemViewModel(MdRunConnection connection, IConnectionDriver? driver, IReadOnlyList<string> secretNames)
    {
        Name = connection.Name;
        DriverId = connection.Driver;
        Driver = driver;
        _extra = connection.Extra;
        var schema = driver?.Params ?? [];
        _otherParams = connection.Params.Where(p => schema.All(s => s.Key != p.Key))
            .ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        foreach (var param in schema.Where(p => !p.Advanced).Concat(schema.Where(p => p.Advanced)))
        {
            var field = new ConnectionFieldViewModel(param, connection.Params.GetValueOrDefault(param.Key), secretNames)
            {
                FileCreator = driver,
            };
            field.Edited += OnChanged;
            Fields.Add(field);
        }
        UpdateProblems();
    }

    private void OnChanged()
    {
        EditCount++;
        TestResult = null;
        UpdateProblems();
        Edited?.Invoke();
    }

    private void UpdateProblems()
    {
        var connection = ToConnection();
        var placeholders = connection.Params.SelectMany(p => p.Value.Texts().Select(t => (p.Key, MdRunPlaceholders.Parse(t).Error)))
            .Where(p => p.Error is not null).Select(p => $"{p.Key}: {p.Error}");
        var problems = Fields.Select(f => f.MapError).OfType<string>().Concat(placeholders).Concat(Driver?.Validate(connection) ?? []).ToList();
        if (Driver is null) problems.Add(ConnectionDriverRegistry.MissingDriverMessage(DriverId));
        Problems = problems.Count == 0 ? null : string.Join("\n", problems);
    }

    // Driver parameters in the driver's order, then the ones it doesn't define.
    internal MdRunConnection ToConnection()
    {
        var parameters = new Dictionary<string, MdRunValue>(StringComparer.Ordinal);
        foreach (var param in Driver?.Params ?? [])
            if (Fields.First(f => f.Param.Key == param.Key).ToValue() is { } value) parameters[param.Key] = value;
        foreach (var (key, value) in _otherParams) parameters[key] = value;
        return new MdRunConnection { Name = Name.Trim(), Driver = DriverId, Params = parameters, Extra = _extra };
    }
}
