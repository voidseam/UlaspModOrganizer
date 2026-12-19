namespace UlaspModOrganizer.Sorting;

// Las carpetas que ya existen, para reutilizarlas aunque se escriban algo distinto ("Cheer Wave" = "CheerWave").
// Se sacan de las rutas de los mods: Penumbra no da a otros plugins la lista de carpetas vacías.
public sealed class FolderBook
{
    private readonly HashSet<string> exact = new(StringComparer.OrdinalIgnoreCase);

    public FolderBook(IEnumerable<string> modPaths)
    {
        foreach (var path in modPaths)
            for (var folder = ModPath.Folder(path); folder.Length > 0 && exact.Add(folder); folder = ModPath.Folder(folder)) { }
        All = exact.Order(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public IReadOnlyList<string> All { get; }

    public bool Exists(string folder) => exact.Contains(folder);

    public string Resolve(string folder)
    {
        var result = "";
        foreach (var part in ModPath.CleanFolder(folder).Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            var wanted = ModPath.Combine(result, part);
            result = exact.TryGetValue(wanted, out var existing)
                ? existing
                : All.FirstOrDefault(f => ModPath.Folder(f) == result && Key(ModPath.Leaf(f)) == Key(part)) ?? wanted;
        }
        return result;
    }

    private static string Key(string name)
    {
        var letters = string.Concat(name.Where(char.IsLetterOrDigit)).ToLowerInvariant();
        return letters.Length > 0 ? letters : name;
    }
}
