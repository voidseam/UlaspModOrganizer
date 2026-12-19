namespace UlaspModOrganizer.Templates;

// El aspecto de una carpeta. Los colores en null son los normales de Penumbra.
public sealed record FolderStyle(string Path, string? DisplayName, uint? Expanded, uint? Collapsed, uint? Line, string? SortMode, bool IsSeparator);

// Un separador. Penumbra ordena por su ruta los que van entre carpetas, y por su fecha los que van entre mods sueltos.
public sealed record SeparatorLine(string Path, uint? Color, long Date, bool AmongFolders);

// Todo lo de la lista de Penumbra que no son los mods: carpetas (también las vacías) y separadores.
[Serializable]
public sealed class ListLayout
{
    public List<FolderStyle> Folders { get; set; } = [];
    public List<SeparatorLine> Separators { get; set; } = [];

    // ¿Se ve igual? Las carpetas de más solo cuentan si están vacías: las otras tienen mods que no son del template.
    public bool Matches(ListLayout current, Func<string, bool> hasMods)
    {
        var now = current.Folders.ToDictionary(f => f.Path, StringComparer.OrdinalIgnoreCase);
        var mine = Folders.Select(f => f.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Folders.All(f => now.TryGetValue(f.Path, out var other) && other with { Path = f.Path } == f)
               && current.Folders.All(f => mine.Contains(f.Path) || hasMods(f.Path))
               && Separators.ToHashSet().SetEquals(current.Separators);
    }
}
