namespace UlaspModOrganizer.Sorting;

// Carpetas que se eligen por palabras (posturas, tipos de cuerpo), una por línea: "Carpeta: palabra, otra palabra".
// Gana la primera línea que coincide: el orden es la prioridad.
public sealed class FolderWords
{
    public const int MaxLength = 4000;

    public const string DefaultBodies = """
        LaRue: larue
        Rue: rue
        Lava: lava, lavabod, lb
        YAB: yab, yet another body
        Bibo: bibo
        Gen3: gen3, tight and firm, tight & firm
        TBSE: tbse
        """;

    public const string DefaultPoses = """
        Group: threesome, gang bang, foursome
        Leg Up: leg up, leg lift
        BJ: bj, blowjob, throat, face riding
        Handjob: handjob, handy
        Doggy: doggy, backshots, from behind, all 4s, all fours
        Cowgirl: cowgirl, riding, rider
        Missionary: missionary, the mission
        Sideways: sideways, spooning
        Wall: wall
        Standing: standing, lifting, hanging
        Solo: solo, masturbation, dildo
        """;

    private readonly List<(string Folder, string[] Words)> folders = [];

    public FolderWords(string text)
    {
        foreach (var line in text.Split('\n'))
        {
            var parts = line.Split(':', 2);
            var folder = ModPath.CleanFolder(parts[0].Trim());
            // Sin palabras, se busca el propio nombre de la carpeta.
            var words = (parts.Length > 1 ? parts[1] : "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (folder.Length > 0) folders.Add((folder, words.Length > 0 ? words : [folder]));
        }
    }

    public string? Find(params IReadOnlyCollection<string> texts) => folders.Find(p => p.Words.Any(w => texts.Any(t => Contains(t, w)))).Folder;

    // Busca desde el principio de una palabra y sin contar espacios ni guiones: "legup" = "Leg Up", pero "bj" no está en "Subject".
    // Las palabras muy cortas tienen que estar completas.
    public static bool Contains(string name, string word)
    {
        var letters = word.Where(char.IsLetterOrDigit).ToArray();
        if (letters.Length == 0) return false;
        for (var start = 0; start < name.Length; start++)
        {
            if (start > 0 && char.IsLetterOrDigit(name[start - 1])) continue;
            int at = start, found = 0;
            for (; at < name.Length && found < letters.Length; at++)
            {
                if (char.ToLowerInvariant(name[at]) == char.ToLowerInvariant(letters[found])) found++;
                else if (found == 0 || name[at] is not (' ' or '-' or '_')) break;
            }
            if (found == letters.Length && (letters.Length > 3 || at == name.Length || !char.IsLetterOrDigit(name[at]))) return true;
        }
        return false;
    }
}
