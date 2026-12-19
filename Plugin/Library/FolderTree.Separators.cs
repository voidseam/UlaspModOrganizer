using UlaspModOrganizer.Sorting;

namespace UlaspModOrganizer.Library;

// Una carpeta o un separador, en el orden de Penumbra. AmongMods: separador que va entre los mods sueltos, por fecha.
public sealed record FolderLine(string Path, bool IsSeparator, bool AmongMods, uint? Color);

// Separadores: leerlos, ponerlos entre dos carpetas y quitarlos.
public sealed partial class FolderTree
{
    // Las carpetas y separadores que están directamente en esa carpeta ("" = la lista principal), o null si no existe.
    public List<FolderLine>? ReadLines(string folder) => FindFolder(folder) is { } node
        ? Children(node).Where(c => IsSeparator(c) || folderType.IsInstanceOfType(c))
            .Select(c => new FolderLine(PathOf(c), IsSeparator(c), !(bool)behavesLikeFolder.GetValue(c)!, IsSeparator(c) ? ColorOf(c, separatorType, "Color") : null)).ToList()
        : null;

    // Pone un separador justo debajo de una carpeta; after null: arriba del todo.
    public void AddSeparator(string folder, string? after, uint color)
    {
        var lines = ReadLines(folder) ?? throw new InvalidOperationException($"Folder \"{folder}\" no longer exists.");
        var name = SeparatorName.After(after, lines.Select(l => ModPath.Leaf(l.Path)));
        CreateSeparator(ModPath.Combine(folder, name), color, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), true);
    }

    public void RemoveSeparator(string path)
    {
        var node = FindFolder(ModPath.Folder(path)) is { } parent
            ? Children(parent).FirstOrDefault(c => IsSeparator(c) && PathOf(c) == path)
            : null;
        if (node is not null) delete.Invoke(fileSystem, [node]);
    }

    private object? FindFolder(string path)
    {
        var node = root.GetValue(fileSystem);
        foreach (var part in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
            node = node is null ? null : Children(node).FirstOrDefault(c => folderType.IsInstanceOfType(c)
                && ModPath.Leaf(PathOf(c)).Equals(part, StringComparison.OrdinalIgnoreCase));
        return node;
    }

    private bool IsSeparator(object node) => separatorType.IsInstanceOfType(node);

    private string PathOf(object node) => (string)fullPath.GetValue(node)!;
}
