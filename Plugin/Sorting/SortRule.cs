namespace UlaspModOrganizer.Sorting;

// "Si el mod es de este tipo y/o su nombre o autor contiene alguna de estas palabras, va a esta carpeta." Gana la primera que coincide.
[Serializable]
public sealed class SortRule
{
    public List<string> Words { get; set; } = [];

    // Los mods con alguna de estas palabras no son para esta regla: siguen con las de abajo.
    public List<string> Excluded { get; set; } = [];

    // Antes era un solo texto: se lee de las configuraciones viejas y ya no se guarda.
    public string NameContains { set => Words.AddRange(value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)); }

    public ModKind Kind { get; set; } = ModKind.Any;
    public string Folder { get; set; } = "";
    public bool FolderPerEmote { get; set; }
    public bool FolderPerAuthor { get; set; }
    public bool AdultOnly { get; set; } // regla NSFW: solo los mods que parecen +18 (ver AdultFinder)
    public bool OnlyWords { get; set; } // solo en reglas NSFW: las palabras limitan la regla en vez de sumarle mods
    public bool FolderPerPose { get; set; } // solo en reglas NSFW
    public string Poses { get; set; } = ""; // ver FolderWords

    public bool FolderPerJob { get; set; } // solo en los tipos de CanSplitByJob
    public static bool CanSplitByJob(ModKind kind) => kind is ModKind.Actions or ModKind.Vfx or ModKind.BattlePoses;

    // Solo en reglas de emotes: los packs con muchas animaciones, en su propia subcarpeta.
    public const int MinPackSize = 2, MaxPackSize = 999;
    public bool PacksApart { get; set; }
    public string PacksFolder { get; set; } = "Packs";
    public int PackSize { get; set; } = 20; // animaciones
    public const int DefaultPackEmotes = 6;
    public int PackEmotes { get; set; } = DefaultPackEmotes;

    // Solo en reglas de ropa.
    public bool FolderPerBody { get; set; }
    public string Bodies { get; set; } = "";
    public bool SinglesApart { get; set; } // los mods de una sola pieza, en su propia subcarpeta
    public string SinglesFolder { get; set; } = "Solo stuff";

    // Una regla sin condición se lo llevaría todo, y sin carpeta no llevaría a ninguna parte: no cuentan.
    [Newtonsoft.Json.JsonIgnore]
    public bool IsComplete => ModPath.CleanFolder(Folder).Length > 0 && (Kind != ModKind.Any || AdultOnly || Words.Count > 0);

    // Si es una regla NSFW, falta comprobar eso aparte: no depende solo del nombre y el tipo.
    public bool Matches(string modName, string author, ModTraits traits) =>
        IsComplete && !Excludes(modName, author)
        && (Words.Count == 0 || (AdultOnly && !OnlyWords) || HasWord(modName, author))
        && (Kind is ModKind.Any or ModKind.Other || Kind == traits.Main || Kind == traits.Detail?.Kind);

    public bool HasWord(string modName, string author) => HasAny(Words, modName, author);
    public bool Excludes(string modName, string author) => HasAny(Excluded, modName, author);

    private static bool HasAny(List<string> words, string modName, string author) =>
        words.Any(w => FolderWords.Contains(modName, w) || FolderWords.Contains(author, w));

    public bool SameAs(SortRule other) => Words.SequenceEqual(other.Words) && Excluded.SequenceEqual(other.Excluded) && Values.Equals(other.Values);

    private object Values => (Kind, Folder, FolderPerEmote, FolderPerAuthor, (AdultOnly, OnlyWords), (FolderPerPose, Poses), (FolderPerBody, Bodies), (SinglesApart, SinglesFolder), (PacksApart, PacksFolder, PackSize, PackEmotes, FolderPerJob));

    public SortRule Clone()
    {
        var copy = (SortRule)MemberwiseClone();
        copy.Words = [.. Words];
        copy.Excluded = [.. Excluded];
        return copy;
    }

    public static List<SortRule> Defaults() =>
    [
        new() { Kind = ModKind.Clothes, Folder = "Clothes" },
        new() { Kind = ModKind.Accessories, Folder = "Accessories" },
        new() { Kind = ModKind.Weapons, Folder = "Weapons" },
        new() { Kind = ModKind.Hair, Folder = "Hair" },
        // Los concretos, antes que los generales.
        new() { Kind = ModKind.Sculpts, Folder = "Skins/Sculpts" },
        new() { Kind = ModKind.Makeup, Folder = "Skins/Makeup" },
        new() { Kind = ModKind.Eyes, Folder = "Skins/Eyes" },
        new() { Kind = ModKind.Tattoos, Folder = "Skins/Tattoos" },
        new() { Kind = ModKind.Skins, Folder = "Skins" },
        new() { Kind = ModKind.Face, Folder = "Face" },
        new() { Kind = ModKind.Body, Folder = "Body" },
        new() { Kind = ModKind.EarsAndTails, Folder = "Ears and Tails" },
        new() { Kind = ModKind.Emotes, Folder = "Emotes", FolderPerEmote = true, PacksApart = true },
        new() { Kind = ModKind.Idles, Folder = "Idles" },
        new() { Kind = ModKind.BattlePoses, Folder = "Battle Poses", FolderPerJob = true },
        new() { Kind = ModKind.Animations, Folder = "Other Animations" },
        new() { Kind = ModKind.Actions, Folder = "Actions", FolderPerJob = true },
        new() { Kind = ModKind.Vfx, Folder = "VFX" },
        new() { Kind = ModKind.Npcs, Folder = "NPCs and Pets" },
        new() { Kind = ModKind.Companions, Folder = "Mounts and Minions" },
        new() { Kind = ModKind.Music, Folder = "Music" },
        new() { Kind = ModKind.Sounds, Folder = "Sounds" },
        new() { Kind = ModKind.World, Folder = "World" },
        new() { Kind = ModKind.Interface, Folder = "Interface" },
        new() { Kind = ModKind.Other, Folder = "Unorganized" },
    ];

    // Las reglas de fábrica de los tipos que no tienen ninguna.
    public static List<SortRule> Missing(IReadOnlyList<SortRule> rules) => Defaults().Where(d => rules.All(r => r.AdultOnly || r.Kind != d.Kind)).ToList();

    // Las añade cada una en su sitio: las concretas van antes que las generales.
    public static void AddMissing(List<SortRule> rules)
    {
        var order = Defaults().Select(d => d.Kind).ToList();
        foreach (var rule in Missing(rules))
        {
            var at = rules.FindIndex(r => !r.AdultOnly && order.IndexOf(r.Kind) > order.IndexOf(rule.Kind));
            rules.Insert(at < 0 ? rules.Count : at, rule);
        }
    }
}
