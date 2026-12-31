using System.Text.Json;
using System.Text.RegularExpressions;

namespace SignalLab.Core;

/// <summary>A file or folder of a scenario; the path is relative to the scenario folder, with '/'.</summary>
public sealed record FileEntry(string Path, bool IsFolder)
{
    public string Name => Path[(Path.LastIndexOf('/') + 1)..];
    public int Depth => Path.Count(c => c == '/');
}

/// <summary>
/// The workspace: one folder per scenario. Every path is checked to stay inside its scenario, and nothing is deleted:
/// removed files are moved to <c>scenarios/.trash</c>.
/// </summary>
public sealed partial class ScenarioCatalog(string root)
{
    public const string Manifest = "scenario.json";
    private const long MaxFileBytes = 1_000_000;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true,
    };

    public string Root { get; } = System.IO.Path.GetFullPath(root);

    public IReadOnlyList<Scenario> All()
    {
        if (!Directory.Exists(Root)) return [];
        var result = new List<Scenario>();
        foreach (var folder in Directory.GetDirectories(Root).Order(StringComparer.OrdinalIgnoreCase))
        {
            var id = System.IO.Path.GetFileName(folder);
            if (!ValidId().IsMatch(id) || !File.Exists(System.IO.Path.Combine(folder, Manifest))) continue;
            try { result.Add(Load(id)); }
            catch (Exception e) when (e is JsonException or IOException) { result.Add(new Scenario { Id = id, Name = $"{id} (invalid {Manifest})" }); }
        }
        return result;
    }

    public Scenario Load(string id) => Parse(File.ReadAllText(System.IO.Path.Combine(Folder(id), Manifest))) with { Id = id };

    private static Scenario Parse(string json) => JsonSerializer.Deserialize<Scenario>(json, Json) ?? throw new JsonException("Empty scenario.");

    public string Folder(string id)
    {
        if (!ValidId().IsMatch(id)) throw new ArgumentException($"Invalid scenario id '{id}'.");
        return System.IO.Path.Combine(Root, id);
    }

    /// <summary>The full path of a file of a scenario. Rejects anything that would leave the scenario folder.</summary>
    public string Resolve(string id, string path)
    {
        var parts = path.Replace('\\', '/').Split('/');
        if (parts.Any(part => !ValidName(part)))
            throw new ArgumentException($"Invalid name '{path}': use letters, digits, space, '.', '_' and '-'; names cannot start with a dot.");
        return System.IO.Path.Combine([Folder(id), .. parts]);
    }

    private static bool ValidName(string name)
        => name.Length is > 0 and <= 80 && FileNameCharacters().IsMatch(name) && !name.StartsWith('.') && !name.EndsWith('.') && name.Trim() == name;

    /// <summary>Folders first, then files, depth first.</summary>
    public IReadOnlyList<FileEntry> Files(string id)
    {
        var result = new List<FileEntry>();
        Walk(Folder(id), "");
        return result;

        void Walk(string folder, string prefix)
        {
            if (!Directory.Exists(folder) || result.Count > 500) return;
            foreach (var child in Directory.GetDirectories(folder).Order(StringComparer.OrdinalIgnoreCase))
            {
                var name = System.IO.Path.GetFileName(child);
                if (!ValidName(name) || name == "__pycache__") continue;
                result.Add(new FileEntry(prefix + name, true));
                Walk(child, prefix + name + "/");
            }
            foreach (var file in Directory.GetFiles(folder).Order(StringComparer.OrdinalIgnoreCase))
            {
                var name = System.IO.Path.GetFileName(file);
                if (ValidName(name)) result.Add(new FileEntry(prefix + name, false));
            }
        }
    }

    public bool Exists(string id, string path) => File.Exists(Resolve(id, path));

    public string? Read(string id, string path)
    {
        var file = new FileInfo(Resolve(id, path));
        if (!file.Exists) return null;
        if (file.Length > MaxFileBytes) throw new InvalidOperationException($"'{path}' is too large to open.");
        return File.ReadAllText(file.FullName);
    }

    public void Write(string id, string path, string text)
    {
        if (path.Equals(Manifest, StringComparison.OrdinalIgnoreCase))
        {
            try { Parse(text); }
            catch (JsonException e) { throw new InvalidOperationException($"{Manifest} was not saved: {e.Message}"); }
        }
        File.WriteAllText(Resolve(id, path), text);
    }

    public void CreateFile(string id, string path, string text = "")
    {
        var full = Resolve(id, path);
        if (File.Exists(full) || Directory.Exists(full)) throw new InvalidOperationException($"'{path}' already exists.");
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
        // PySharp imports only from folders that have __init__.py (CPython does not require it).
        if (!path.EndsWith(".py", StringComparison.OrdinalIgnoreCase)) return;
        for (var folder = System.IO.Path.GetDirectoryName(full)!; folder.Length > Folder(id).Length; folder = System.IO.Path.GetDirectoryName(folder)!)
        {
            var init = System.IO.Path.Combine(folder, "__init__.py");
            if (!File.Exists(init)) File.WriteAllText(init, "");
        }
    }

    public void CreateFolder(string id, string path)
    {
        var full = Resolve(id, path);
        if (File.Exists(full) || Directory.Exists(full)) throw new InvalidOperationException($"'{path}' already exists.");
        Directory.CreateDirectory(full);
    }

    public void Rename(string id, string path, string newPath)
    {
        Protect(path);
        var from = Resolve(id, path);
        var to = Resolve(id, newPath);
        if (File.Exists(to) || Directory.Exists(to)) throw new InvalidOperationException($"'{newPath}' already exists.");
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(to)!);
        if (Directory.Exists(from)) Directory.Move(from, to);
        else File.Move(from, to);
    }

    /// <summary>Moves a file or folder to the trash of the workspace.</summary>
    public void Delete(string id, string path)
    {
        Protect(path);
        var from = Resolve(id, path);
        var to = System.IO.Path.Combine(Root, ".trash", $"{DateTime.Now:yyyyMMdd-HHmmss-fff}", id, path);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(to)!);
        if (Directory.Exists(from)) Directory.Move(from, to);
        else File.Move(from, to);
    }

    private static void Protect(string path)
    {
        if (path.Equals(Manifest, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException($"{Manifest} cannot be renamed or removed.");
    }

    /// <summary>Creates a scenario with a minimal simulator and detector in both languages.</summary>
    public Scenario Create(string name)
    {
        var id = NotIdCharacters().Replace(name.Trim().ToLowerInvariant(), "-").Trim('-');
        if (id.Length == 0) throw new ArgumentException("The name needs at least one letter or digit.");
        if (Directory.Exists(Folder(id))) throw new InvalidOperationException($"The scenario '{id}' already exists.");
        Directory.CreateDirectory(Folder(id));
        var scenario = new Scenario
        {
            Id = id, Name = name.Trim(), Description = "New scenario.", DurationHours = 2, StepSeconds = 10,
            Signals = [new SignalInfo("demo/value", "Demo value", "unit")],
        };
        File.WriteAllText(System.IO.Path.Combine(Folder(id), Manifest), JsonSerializer.Serialize(scenario, Json));
        foreach (var (path, text) in Templates.All) Write(id, path, text);
        return scenario;
    }

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex ValidId();

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NotIdCharacters();

    [GeneratedRegex(@"^[A-Za-z0-9 ._\-]+$")]
    private static partial Regex FileNameCharacters();
}
