using System.Collections;
using System.Reflection;
using UlaspModOrganizer.Sorting;

namespace UlaspModOrganizer.Library;

// Autor, descripción, etiquetas y nombres de las opciones de cada mod. La API oficial no los da, así que se leen de lo que Penumbra tiene en
// memoria, sin abrir archivos. Si una versión nueva los cambia de sitio, lanza un error y las reglas usan solo el nombre.
public static class ModInfoReader
{
    public static Dictionary<string, ModInfo> Read(object adapter)
    {
        var infos = new Dictionary<string, ModInfo>();
        foreach (var mod in (IEnumerable)FolderTree.FindProperty(adapter.GetType(), "Storage").GetValue(adapter)!)
        {
            object? Get(string name) => FolderTree.FindProperty(mod.GetType(), name).GetValue(mod);
            infos[(string)Get("Identifier")!] = new ModInfo((string?)Get("Author") ?? "", (string?)Get("Description") ?? "",
                [.. (IEnumerable<string>)Get("ModTags")!], OptionNames(mod), [.. (IEnumerable<string>)Get("LocalTags")!]);
        }
        return infos;
    }

    // Rutas del juego, en minúsculas, de todas las opciones de cada mod.
    public static Dictionary<string, HashSet<string>> ReadFiles(object adapter, IReadOnlySet<string> directories)
    {
        var files = new Dictionary<string, HashSet<string>>();
        foreach (var mod in (IEnumerable)FolderTree.FindProperty(adapter.GetType(), "Storage").GetValue(adapter)!)
        {
            var directory = (string)FolderTree.FindProperty(mod.GetType(), "Identifier").GetValue(mod)!;
            if (!directories.Contains(directory)) continue;
            var paths = files[directory] = [];
            foreach (var container in (IEnumerable)FolderTree.FindProperty(mod.GetType(), "AllDataContainers").GetValue(mod)!)
                foreach (var path in ((IDictionary)Property(container.GetType(), "Files").GetValue(container)!).Keys)
                    paths.Add(path.ToString()!.ToLowerInvariant());
        }
        return files;
    }

    private static List<string> OptionNames(object mod)
    {
        var names = new List<string>();
        foreach (var group in (IEnumerable)FolderTree.FindField(mod.GetType(), "Groups").GetValue(mod)!)
        {
            names.Add(NameOf(group));
            foreach (var option in (IEnumerable)Property(group.GetType(), "Options").GetValue(group)!) names.Add(NameOf(option));
        }
        return names;
    }

    private static string NameOf(object item) => (string?)Property(item.GetType(), "Name").GetValue(item) ?? "";

    // Hay decenas de miles de opciones de unos pocos tipos: se busca una vez por tipo.
    private static readonly Dictionary<(Type, string), PropertyInfo> Known = [];

    // Algunos tipos de grupo solo tienen estos datos a través de su interfaz.
    internal static PropertyInfo Property(Type type, string name)
    {
        if (Known.TryGetValue((type, name), out var known)) return known;
        return Known[(type, name)] = type.GetInterfaces().Select(i => i.GetProperty(name)).FirstOrDefault(p => p is not null) ?? FolderTree.FindProperty(type, name);
    }
}
