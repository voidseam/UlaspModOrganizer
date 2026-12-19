using System.Text.RegularExpressions;

namespace UlaspModOrganizer.Sorting;

// Lo que el autor escribió sobre su mod. Options: los nombres de sus grupos y opciones. Tags: las del autor; OwnTags: las que puso el jugador en Penumbra.
public sealed record ModInfo(string Author, string Description, IReadOnlyList<string> Tags, IReadOnlyList<string>? Options = null, IReadOnlyList<string>? OwnTags = null);

// Por qué un mod parece NSFW. Sure: lo dice su nombre o una etiqueta del jugador; lo demás es solo una sospecha y decide el jugador.
public sealed record AdultSign(bool Sure, string Reason);

// exceptions: los mods que el jugador marcó como "Not NSFW".
// Reconoce los mods NSFW por sus avisos y por su autor: quien ya tiene mods en la carpeta NSFW suele hacer más.
public sealed partial class AdultFinder(IReadOnlyList<ModEntry> mods, IReadOnlyDictionary<string, ModInfo> infos, IReadOnlySet<string>? exceptions = null)
{
    // "No NSFW" o "non-nsfw" avisan de lo contrario.
    [GeneratedRegex(@"(?<!\b(no|not|non)[\s-]*)nsfw|(?<!\d)(18|21)\s?\+(?!\d)|(?<![\d+])\+\s?(18|21)(?!\d)|\badults? only\b|\badult content\b|\bexplicit content\b|\blewd|\berotic|\bhentai\b|\bporn|\bsex\b",
        RegexOptions.IgnoreCase)]
    private static partial Regex Warning();

    // En una descripción, palabras como "erotic" o "sex" salen por muchos motivos: solo cuentan los avisos claros.
    [GeneratedRegex(@"(?<!\b(no|not|non)[\s-]*)nsfw|(?<!\d)(18|21)\s?\+(?!\d)|\badults? only\b|\badult content\b|\bexplicit content\b|\bhentai\b|\bporn", RegexOptions.IgnoreCase)]
    private static partial Regex ClearWarning();

    // Muchos no avisan, pero el nombre lo deja claro. Solo se miran en el nombre: en las descripciones salen por otros motivos.
    [GeneratedRegex(@"fuck|blow ?job|hand ?job|\bbj\b|gang ?bang|threesome|masturbat|\bdildo|\bcum\b|\bpussy\b|\bplaps?\b", RegexOptions.IgnoreCase)]
    private static partial Regex ClearName();

    // Pueden ser otra cosa (un disfraz de vaquera, por ejemplo).
    [GeneratedRegex(@"\bdoggy|\bcowgirl|\bmissionary|\bbackshots?\b|\bleg ?up\b|\bface riding", RegexOptions.IgnoreCase)]
    private static partial Regex MaybeName();

    // Los archivos propios de un mod suelen tener nombres muy claros: "claimedplaps.scd".
    [GeneratedRegex(@"plap|nsfw|blowjob|fuck|(?<![a-z])cum(?![a-z])|(?<![a-z])sex(?![a-z])", RegexOptions.IgnoreCase)]
    private static partial Regex ClearFile();

    public static string? AdultFile(IEnumerable<string> files) => files.Select(f => f[(f.LastIndexOf('/') + 1)..]).FirstOrDefault(f => ClearFile().IsMatch(f));

    private readonly Dictionary<string, Dictionary<string, int>> authorsByFolder = new(StringComparer.OrdinalIgnoreCase);

    public bool IsException(ModEntry mod) => exceptions?.Contains(mod.Directory) == true;

    // folder: la carpeta NSFW de la regla. null: nada indica que el mod sea NSFW.
    public AdultSign? Check(ModEntry mod, string folder)
    {
        if (IsException(mod)) return null;
        if (Warning().Match(mod.Name) is { Success: true } inName) return new AdultSign(true, $"Name contains \"{inName.Value}\".");
        if (ClearName().Match(mod.Name) is { Success: true } clear) return new AdultSign(true, $"Name contains \"{clear.Value}\".");
        var maybe = MaybeName().Match(mod.Name) is { Success: true } hint ? new AdultSign(false, $"Maybe NSFW: its name contains \"{hint.Value}\".") : null;
        if (infos.GetValueOrDefault(mod.Directory) is not { } info) return maybe;
        if (info.OwnTags?.FirstOrDefault(t => Warning().IsMatch(t)) is { } own) return new AdultSign(true, $"You tagged it \"{own}\".");
        if (Warning().Match(info.Author) is { Success: true } inAuthor) return new AdultSign(true, $"Its author's name contains \"{inAuthor.Value}\".");
        // Los autores la ponen también en ropa y bailes normales.
        if (info.Tags.FirstOrDefault(t => Warning().IsMatch(t)) is { } tag) return new AdultSign(false, $"Maybe NSFW: its author tagged it \"{tag}\".");
        if (AuthorsIn(folder).GetValueOrDefault(info.Author.Trim()) is var others and > 0)
            return new AdultSign(false, $"Maybe NSFW: you have {others} more by {info.Author.Trim()} in {folder}.");
        if (ClearWarning().Match(info.Description) is { Success: true } inText)
            return new AdultSign(false, $"Maybe NSFW: its description says \"{inText.Value}\".");
        return maybe;
    }

    private Dictionary<string, int> AuthorsIn(string folder)
    {
        if (authorsByFolder.TryGetValue(folder, out var authors)) return authors;
        authors = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var mod in mods.Where(m => !IsException(m) && ModPath.IsInside(m.Path, folder)))
            if (infos.GetValueOrDefault(mod.Directory)?.Author.Trim() is { Length: > 0 } author && !author.Equals("Unknown", StringComparison.OrdinalIgnoreCase))
                authors[author] = authors.GetValueOrDefault(author) + 1;
        return authorsByFolder[folder] = authors;
    }
}
