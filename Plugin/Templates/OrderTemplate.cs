using UlaspModOrganizer.Sorting;

namespace UlaspModOrganizer.Templates;

// Una foto del orden: dónde estaba cada mod en la lista de Penumbra.
[Serializable]
public sealed class OrderTemplate
{
    public string Name { get; set; } = "";
    public DateTime SavedAt { get; set; }
    public Dictionary<string, string> Paths { get; set; } = []; // carpeta del mod en disco → ruta en la lista
    public Dictionary<string, string> Names { get; set; } = []; // carpeta del mod en disco → nombre del mod

    // Carpetas, colores y separadores. null: no se pudieron leer, o el cambio que deshace no los tocó.
    public ListLayout? Layout { get; set; }

    public static OrderTemplate Capture(string name, IEnumerable<ModEntry> mods, ListLayout? layout, DateTime now)
    {
        var template = new OrderTemplate { Name = name };
        template.Update(mods, layout, now);
        return template;
    }

    public void Update(IEnumerable<ModEntry> mods, ListLayout? layout, DateTime now)
    {
        var list = mods.ToList();
        SavedAt = now;
        Layout = layout;
        Paths = list.ToDictionary(m => m.Directory, m => m.Path);
        Names = list.ToDictionary(m => m.Directory, m => m.Name);
    }

    public TemplateDiff Compare(IReadOnlyList<ModEntry> installed, ListLayout? current = null)
    {
        var byDirectory = installed.ToDictionary(m => m.Directory);
        var added = installed.Where(m => !Paths.ContainsKey(m.Directory)).ToList();
        // Cuántos de los que faltan se llaman igual: si hay más de uno, no se puede saber cuál es cuál.
        var lost = Paths.Keys.Where(d => !byDirectory.ContainsKey(d)).CountBy(d => Names.GetValueOrDefault(d, "")).ToDictionary();
        var wanted = new Dictionary<string, string>();
        int inPlace = 0, missing = 0;

        foreach (var (directory, path) in Paths)
        {
            if (!byDirectory.TryGetValue(directory, out var mod))
            {
                // ¿Se reinstaló con otra carpeta en disco? Solo si hay un único candidato con ese nombre.
                var name = Names.GetValueOrDefault(directory, "");
                var same = added.Where(m => m.Name == name).Take(2).ToList();
                if (same.Count != 1 || lost[name] != 1)
                {
                    missing++;
                    continue;
                }
                mod = same[0];
                added.Remove(mod);
            }

            if (SamePlace(mod, path)) inPlace++;
            else wanted[mod.Directory] = path;
        }
        var sameLayout = Layout is null || current is null || Layout.Matches(current, new FolderBook(installed.Select(m => m.Path)).Exists);
        return new TemplateDiff(wanted, inPlace, added.Count, missing, sameLayout);
    }

    // Penumbra vuelve a repartir los números de los nombres repetidos ("X", "X (2)") al arrancar: eso no es otro orden.
    private static bool SamePlace(ModEntry mod, string path) =>
        mod.Path == path
        || (ModPath.Folder(mod.Path) == ModPath.Folder(path)
            && ModPath.HasDefaultName(mod.Path, mod.Name) && ModPath.HasDefaultName(path, mod.Name));
}

// Wanted: los que cambian de sitio. Added: instalados después (se quedan donde están). Missing: ya no están instalados.
// SameLayout: las carpetas, colores y separadores ya están igual.
public sealed record TemplateDiff(IReadOnlyDictionary<string, string> Wanted, int InPlace, int Added, int Missing, bool SameLayout)
{
    public bool InUse => Wanted.Count == 0 && SameLayout;
}
