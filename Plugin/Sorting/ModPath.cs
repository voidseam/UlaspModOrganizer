namespace UlaspModOrganizer.Sorting;

// Rutas de la lista de Penumbra: "Carpeta/Subcarpeta/Nombre del mod". No son rutas del disco.
public static class ModPath
{
    public static string Folder(string path) => path.LastIndexOf('/') is var i and >= 0 ? path[..i] : "";

    public static string Leaf(string path) => path[(path.LastIndexOf('/') + 1)..];

    public static string Combine(string folder, string leaf) => folder.Length == 0 ? leaf : $"{folder}/{leaf}";

    // ¿Está en esa carpeta o en una de sus subcarpetas? La carpeta vacía es la raíz: solo lo que está suelto.
    public static bool IsInside(string path, string folder) =>
        folder.Length == 0 ? !path.Contains('/') : path.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase);

    // Deja una carpeta escrita a mano como la guarda Penumbra: sin espacios sobrantes ni barras repetidas.
    public static string CleanFolder(string folder) =>
        string.Join('/', folder.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    // Penumbra cambia las barras del nombre de un mod, porque la barra separa carpetas.
    public static string LeafForName(string modName) =>
        modName.Trim() is { Length: > 0 } name ? name.Replace('/', '\\') : "<None>";

    // "Nombre (2)" → "Nombre": el número que pone Penumbra cuando dos mods se llaman igual.
    public static string WithoutNumber(string leaf)
    {
        if (!leaf.EndsWith(')')) return leaf;
        var open = leaf.LastIndexOf('(');
        return open >= 2 && leaf[open - 1] == ' ' && uint.TryParse(leaf[(open + 1)..^1], out _) ? leaf[..(open - 1)] : leaf;
    }

    // ¿El jugador no le puso un nombre propio en la lista? (es el nombre del mod, con número o sin él)
    public static bool HasDefaultName(string path, string modName)
    {
        var leaf = Leaf(path);
        var name = LeafForName(modName);
        return leaf == name || WithoutNumber(leaf) == name;
    }
}
