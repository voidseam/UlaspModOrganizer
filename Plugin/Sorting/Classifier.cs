using System.Text.RegularExpressions;

namespace UlaspModOrganizer.Sorting;

// Qué es un mod. Main: el tipo que más cambia (null si no se sabe). Sure: no mezcla tipos distintos.
// Pieces: cuántas piezas distintas de equipo cambia (cabeza, cuerpo, manos...).
public sealed record ModTraits(ModKind? Main, bool Sure, IReadOnlyList<ModKind> Kinds, IReadOnlyList<string> Emotes, int Pieces = 0, LookDetail? Detail = null, int Animations = 0)
{
    public IReadOnlyList<string> Actions { get; init; } = [];
    public IReadOnlyList<Job> Jobs { get; init; } = [];
    public string? AdultFile { get; init; } // un archivo suyo cuyo nombre solo se usa en mods NSFW

    public static readonly ModTraits Unknown = new(null, false, [], []);
}

// Decide el tipo de un mod a partir de los nombres que Penumbra da a lo que cambia.
public static partial class Classifier
{
    private const string EmotePrefix = "Emote: ", ActionPrefix = "Action: ";

    [GeneratedRegex(@" (Hair|Face|Tail|Ear|Body)( \([^)]*\))? \d+$")]
    private static partial Regex BodyPart();

    [GeneratedRegex(@"\((Mount|Minion|Companion|Accessory)\)$")]
    private static partial Regex Companion();

    public static ModTraits Classify(IEnumerable<ChangedThing> things)
    {
        var counts = new Dictionary<ModKind, int>();
        var emotes = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var pieces = new HashSet<string>();
        var actions = new List<string>();
        foreach (var thing in things)
        {
            if (KindOf(thing) is not { } kind) continue;
            counts[kind] = counts.GetValueOrDefault(kind) + 1;
            if (kind is ModKind.Clothes or ModKind.Accessories) pieces.Add(thing.Gear!);
            if (kind == ModKind.Actions) actions.Add(thing.Name[ActionPrefix.Length..].Trim());
            if (kind == ModKind.Emotes) emotes.Add(thing.Name[EmotePrefix.Length..].Trim());
        }

        // Los iconos y la interfaz suelen acompañar a otra cosa: solo cuentan si no hay nada más.
        if (counts.Count > 1) counts.Remove(ModKind.Interface);
        // Un conjunto con sus accesorios es ropa.
        if (counts.ContainsKey(ModKind.Clothes) && counts.Remove(ModKind.Accessories, out var accessories))
            counts[ModKind.Clothes] += accessories;
        if (counts.Count == 0) return ModTraits.Unknown;

        var kinds = counts.OrderByDescending(c => c.Value).ThenBy(c => c.Key).Select(c => c.Key).ToList();
        return new ModTraits(kinds[0], kinds.Count == 1, kinds, emotes.ToList(), pieces.Count) { Actions = actions };
    }

    private static ModKind? KindOf(ChangedThing thing)
    {
        var name = thing.Name;
        if (thing.Gear is { } gear)
        {
            // "Smallclothes" es el cuerpo sin ropa: lo cambian los mods de cuerpo.
            if (name.Contains("Smallclothes", StringComparison.OrdinalIgnoreCase)) return ModKind.Body;
            return gear switch
            {
                "Head" or "Body" or "Hands" or "Legs" or "Feet" => ModKind.Clothes,
                "Ears" or "Neck" or "Wrists" or "Finger" or "Glasses" => ModKind.Accessories,
                "Unknown" => null,
                _ => ModKind.Weapons,
            };
        }

        if (name.StartsWith(EmotePrefix, StringComparison.Ordinal)) return ModKind.Emotes;
        if (name.StartsWith(ActionPrefix, StringComparison.Ordinal)) return ModKind.Actions;
        if (name.StartsWith("Icon: ", StringComparison.Ordinal) || name == "Interface") return ModKind.Interface;
        if (name.StartsWith("Customization: ", StringComparison.Ordinal))
        {
            if (name.EndsWith("Skin Textures", StringComparison.Ordinal)) return ModKind.Body;
            if (name.Contains("Face Decal") || name.Contains("All Eyes")) return ModKind.Face;
            var part = BodyPart().Match(name);
            return !part.Success ? null : part.Groups[1].Value switch
            {
                "Hair" => ModKind.Hair,
                "Face" => ModKind.Face,
                "Body" => ModKind.Body,
                _ => ModKind.EarsAndTails,
            };
        }
        return Companion().IsMatch(name) ? ModKind.Companions : null;
    }
}
