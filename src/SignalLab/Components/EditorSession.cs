namespace SignalLab.Components;

/// <summary>An open file in the editor, with the text not yet saved.</summary>
public sealed class EditorTab
{
    public required string Scenario { get; init; }
    public required string Path { get; set; }
    public string Text { get; set; } = "";
    public string Saved { get; set; } = "";
    public bool Dirty => Text.ReplaceLineEndings("\n") != Saved.ReplaceLineEndings("\n");
    public string Name => Path[(Path.LastIndexOf('/') + 1)..];
}

/// <summary>What is open in the editor of one browser; it survives moving between pages.</summary>
public sealed class EditorSession
{
    public List<EditorTab> Tabs { get; } = [];
    public Dictionary<string, string> Active { get; } = [];
    public HashSet<string> Collapsed { get; } = [];
}
