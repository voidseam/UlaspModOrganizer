using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace UlaspModOrganizer.Sorting;

// Un juego de reglas guardado con nombre.
[Serializable]
public sealed class RulePreset
{
    public string Name { get; set; } = "";
    public List<SortRule> Rules { get; set; } = [];

    public bool HasSameRules(IReadOnlyList<SortRule> other) => Rules.Count == other.Count && Rules.Zip(other).All(p => p.First.SameAs(p.Second));
}

// Los presets que vienen con el plugin, que no se guardan ni se cambian, y cuál de todos está en uso.
public static class ActivePreset
{
    public const string None = "No rules"; // con el que se empieza: el jugador crea las suyas o elige las carpetas a mano
    public const string Sample = "Sample preset";
    public static readonly string[] BuiltIn = [None, Sample];

    private const string OldSample = "Default"; // así se llamaba hasta la 0.1.2.0

    // null si no es uno de los que vienen con el plugin.
    public static List<SortRule>? BuiltInRules(string? name) => name switch
    {
        None => [],
        Sample => SortRule.Defaults(),
        _ => null,
    };

    // El nombre del preset en uso, para las configuraciones de antes de que las reglas fueran siempre de un preset.
    // Si las reglas no están en ninguno, se guardan en uno nuevo: nunca se pierden.
    public static string Find(string? active, List<SortRule> rules, List<RulePreset> presets)
    {
        // Uno del jugador que ya se llamaba como los de ahora: se queda, con otro nombre.
        foreach (var clash in presets.Where(p => BuiltIn.Contains(p.Name, StringComparer.OrdinalIgnoreCase)).ToList())
        {
            var name = FreeName(clash.Name, presets);
            if (active == clash.Name) active = name;
            clash.Name = name;
        }

        if (active is not null && (BuiltIn.Contains(active) || presets.Any(p => p.Name == active))) return active;
        if (active == OldSample) return Sample;
        if (rules.Count == 0) return None;
        if (presets.Find(p => p.HasSameRules(rules)) is { } same) return same.Name;
        if (new RulePreset { Rules = SortRule.Defaults() }.HasSameRules(rules)) return Sample;
        var free = FreeName("My rules", presets);
        presets.Add(new RulePreset { Name = free, Rules = rules.Select(r => r.Clone()).ToList() });
        return free;
    }

    public static bool NameIsFree(string name, List<RulePreset> presets) =>
        !BuiltIn.Contains(name, StringComparer.OrdinalIgnoreCase) && !presets.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    public static string FreeName(string name, List<RulePreset> presets)
    {
        var free = name;
        for (var i = 2; !NameIsFree(free, presets); i++) free = $"{name} ({i})";
        return free;
    }
}

// Convierte un preset en un texto corto para pegarlo en un chat, y al revés. Solo lleva el nombre y las reglas.
// El texto puede venir de cualquiera: se limita su tamaño y se revisa cada dato antes de usarlo.
public static class RuleCode
{
    private const string Prefix = "UMO1:";
    private const int MaxCode = 50_000, MaxJson = 500_000, MaxRules = 200, MaxWords = 100, MaxName = 60, MaxText = 100, MaxFolder = 200;

    private sealed record Shared(string? Name, List<SharedRule?>? Rules);
    private sealed record SharedRule(string? Type, List<string?>? Words, string? Folder, bool PerEmote, bool Adult,
        bool PerAuthor = false, bool PerPose = false, string? Poses = null,
        bool PerBody = false, string? Bodies = null, bool Singles = false, string? SinglesFolder = null,
        bool Packs = false, string? PacksFolder = null, int PackSize = 0, bool PerJob = false, int PackEmotes = SortRule.DefaultPackEmotes, bool OnlyWords = false, List<string?>? Excluded = null,
        bool? WordsLimit = null, // null: código de la 0.1.0.0, donde las palabras de una regla normal siempre limitaban
        List<string?>? Tags = null, List<string?>? ExcludedTags = null, bool OnlyTags = false);

    public static string Encode(RulePreset preset)
    {
        var shared = new Shared(preset.Name, preset.Rules.Select(r => (SharedRule?)new SharedRule(r.Kind.ToString(), [.. r.Words], r.Folder, r.FolderPerEmote, r.AdultOnly,
            r.FolderPerAuthor, r.FolderPerPose, r.Poses, r.FolderPerBody, r.Bodies, r.SinglesApart, r.SinglesFolder, r.PacksApart, r.PacksFolder, r.PackSize, r.FolderPerJob, r.PackEmotes, r.OnlyWords, [.. r.Excluded], r.OnlyWords, [.. r.Tags], [.. r.ExcludedTags], r.OnlyTags)).ToList());
        using var packed = new MemoryStream();
        using (var zip = new GZipStream(packed, CompressionLevel.SmallestSize)) zip.Write(JsonSerializer.SerializeToUtf8Bytes(shared));
        return Prefix + Convert.ToBase64String(packed.ToArray());
    }

    // null si el texto no es un preset válido.
    public static RulePreset? Decode(string? code)
    {
        code = code?.Trim();
        if (code is null || code.Length > MaxCode || !code.StartsWith(Prefix, StringComparison.Ordinal)) return null;
        try
        {
            using var zip = new GZipStream(new MemoryStream(Convert.FromBase64String(code[Prefix.Length..])), CompressionMode.Decompress);
            // Un texto corto puede descomprimirse en algo enorme: se deja de leer al pasar del límite.
            var json = new byte[MaxJson + 1];
            var length = zip.ReadAtLeast(json, json.Length, throwOnEndOfStream: false);
            if (length > MaxJson) return null;
            var shared = JsonSerializer.Deserialize<Shared>(json.AsSpan(0, length));
            if (shared?.Rules is not { Count: > 0 and <= MaxRules } rules) return null;

            var preset = new RulePreset { Name = Clean(shared.Name, MaxName) is { Length: > 0 } name ? name : "Shared rules" };
            foreach (var rule in rules)
            {
                if (rule is null || !Enum.TryParse<ModKind>(rule.Type, out var kind) || !Enum.IsDefined(kind)) return null;
                preset.Rules.Add(new SortRule
                {
                    Kind = kind, Words = CleanWords(rule.Words), Excluded = CleanWords(rule.Excluded), Tags = CleanWords(rule.Tags), ExcludedTags = CleanWords(rule.ExcludedTags), OnlyTags = rule.OnlyTags, Folder = ModPath.CleanFolder(Clean(rule.Folder, MaxFolder)),
                    FolderPerEmote = rule.PerEmote && kind == ModKind.Emotes, AdultOnly = rule.Adult, OnlyWords = rule.WordsLimit ?? (rule.Adult ? rule.OnlyWords : rule.Words is { Count: > 0 }),
                    FolderPerAuthor = rule.PerAuthor, FolderPerPose = rule.PerPose && rule.Adult,
                    Poses = Clean(rule.Poses, FolderWords.MaxLength, lines: true),
                    FolderPerBody = rule.PerBody && kind == ModKind.Clothes, Bodies = Clean(rule.Bodies, FolderWords.MaxLength, lines: true),
                    SinglesApart = rule.Singles && kind == ModKind.Clothes, SinglesFolder = ModPath.CleanFolder(Clean(rule.SinglesFolder, MaxFolder)),
                    PacksApart = rule.Packs && kind == ModKind.Emotes, PacksFolder = ModPath.CleanFolder(Clean(rule.PacksFolder, MaxFolder)),
                    FolderPerJob = rule.PerJob && SortRule.CanSplitByJob(kind),
                    PackSize = Math.Clamp(rule.PackSize, SortRule.MinPackSize, SortRule.MaxPackSize),
                    PackEmotes = Math.Clamp(rule.PackEmotes, SortRule.MinPackSize, SortRule.MaxPackSize),
                });
            }
            return preset;
        }
        catch (Exception e) when (e is FormatException or InvalidDataException or JsonException)
        {
            return null;
        }
    }

    private static List<string> CleanWords(List<string?>? words) => (words ?? []).Take(MaxWords).Select(w => Clean(w, MaxText)).Where(w => w.Length > 0).ToList();

    private static string Clean(string? text, int max, bool lines = false)
    {
        var clean = new StringBuilder();
        foreach (var c in (text ?? "").Where(c => !char.IsControl(c) || (lines && c == '\n')).Take(max)) clean.Append(c);
        return clean.ToString().Trim();
    }
}
