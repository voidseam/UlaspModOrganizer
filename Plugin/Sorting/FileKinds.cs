using System.Text.RegularExpressions;

namespace UlaspModOrganizer.Sorting;

// El tipo de un mod según las rutas de sus archivos: para los que Penumbra no reconoce y para los que llama "cuerpo" sin serlo.
public static partial class FileKinds
{
    [GeneratedRegex(@"/(s|j|l)_pose\d+_")]
    private static partial Regex SeatedPose();

    [GeneratedRegex(@"/bt_(?!common)[^/]+/(emote/b_pose|resident/)")]
    private static partial Regex BattlePose();

    [GeneratedRegex(@"/bt_common/(emote/pose\d+_|resident/idle\.pap)")]
    private static partial Regex Idle();

    // El efecto de un emote lleva su número: nk1401_emosp04_c0p es de "emote_sp/sp04" (Dote).
    [GeneratedRegex(@"^vfx/emote_sp/.*emosp(\d+)")]
    private static partial Regex EmoteEffect();

    [GeneratedRegex(@"^vfx/common/eff/pop_(tlep|dejo)|^chara/action/normal/telepo")]
    private static partial Regex Teleport();

    [GeneratedRegex(@"^chara/human/c\d+/obj/([a-z]+)/")]
    private static partial Regex BodyPart();

    // Prendas de verdad: estos tres números son el cuerpo sin ropa.
    [GeneratedRegex(@"^chara/equipment/e(?!0000|0279|9903)\d+/.*\.mdl$")]
    private static partial Regex Garment();

    [GeneratedRegex(@"^chara/(?:equipment/(e)(?!0000|0279|9903)|accessory/a)(\d+)/")]
    private static partial Regex Gear();

    [GeneratedRegex(@"/(emote|emote_sp)/[^/]+\.pap$")]
    private static partial Regex EmoteAnimation();

    [GeneratedRegex(@"/(ws|ability|magic|limitbreak)/.*\.pap$")]
    private static partial Regex ActionAnimation();

    private static readonly string[] Underwear =
        ["undies", "underwear", "panties", "lingerie", "bra", "bikini", "stockings", "tights", "pantyhose", "socks", "leggings"];

    // emoteOf: el nombre del emote que usa una animación del juego.
    public static ModTraits Refine(ModTraits traits, IReadOnlyCollection<string> files, string name = "", Func<string, string?>? emoteOf = null)
    {
        if (files.Count == 0) return traits;
        // Las voces de los emotes no son emotes.
        if (traits.Main is null or ModKind.Emotes && files.All(f => f.StartsWith("sound/voice/", StringComparison.Ordinal))) return As(traits, ModKind.Sounds);
        // Todos los teleports juntos, cambien la animación, el efecto o las dos cosas. Los packs de un job también lo tocan: esos no.
        if (traits.Main is null or ModKind.Actions && files.Any(Teleport().IsMatch) && !files.Any(JobFinder.HasCode)) return As(traits, ModKind.Animations);
        if (traits is { Main: ModKind.Body, Detail: null }) return RefineBody(traits, files, name, emoteOf);
        if (traits.Main is ModKind.Clothes or ModKind.Accessories or ModKind.Weapons) return RefineGear(traits, files, emoteOf);
        return traits.Main is null ? FromFiles(traits, files, emoteOf) : traits;
    }

    private static ModTraits As(ModTraits traits, ModKind kind, params string[] emotes) => traits with { Main = kind, Sure = true, Kinds = [kind], Emotes = emotes };

    // Penumbra llama "cuerpo" a todo lo que toca el esqueleto o la piel, aunque sea una animación con físicas o unas medias.
    private static ModTraits RefineBody(ModTraits traits, IReadOnlyCollection<string> files, string name, Func<string, string?>? emoteOf)
    {
        var parts = files.Select(f => BodyPart().Match(f)).Where(m => m.Success).Select(m => m.Groups[1].Value).ToHashSet();
        if (files.Any(Garment().IsMatch) || Says(name, Underwear)) return As(traits, ModKind.Clothes);
        if (parts.Count > 0) return parts.IsSubsetOf(["tail", "zear"]) ? As(traits, ModKind.EarsAndTails) : traits;
        if (files.Any(f => f.StartsWith("chara/equipment/", StringComparison.Ordinal))) return traits;
        if (FromFiles(traits with { Main = null }, files, emoteOf) is { Main: not null } other) return other;
        return Says(name, ["ear", "ears", "tail"]) ? As(traits, ModKind.EarsAndTails) : traits;
    }

    // Una animación puede traer ropa u objetos de escena, y Penumbra cuenta más prendas que emotes. Un conjunto de ropa casi nunca trae animaciones.
    private static ModTraits RefineGear(ModTraits traits, IReadOnlyCollection<string> files, Func<string, string?>? emoteOf)
    {
        var animations = LookClassifier.CountAnimations(files.Where(f => f.StartsWith("chara/human/", StringComparison.Ordinal)));
        var gear = files.Select(f => Gear().Match(f)).Where(m => m.Success).Select(m => m.Groups[1].Value + m.Groups[2].Value).Distinct().Count();
        // Con las armas hace falta que haya un emote: muchas traen su propia pose de combate.
        if (animations == 0 || gear > 2 * animations || (traits.Main == ModKind.Weapons && !traits.Kinds.Contains(ModKind.Emotes))) return traits;

        var emotes = LookClassifier.CountAnimations(files.Where(f => EmoteAnimation().IsMatch(f)));
        var actions = LookClassifier.CountAnimations(files.Where(f => ActionAnimation().IsMatch(f)));
        if (traits.Kinds.Contains(ModKind.Emotes) && emotes >= actions) return As(traits, ModKind.Emotes, [.. traits.Emotes]);
        if (traits.Kinds.Contains(ModKind.Actions)) return As(traits, ModKind.Actions);
        return FromFiles(traits with { Main = null }, files, emoteOf) is { Main: not null } other ? other : traits;
    }

    private static bool Says(string name, string[] words) => words.Any(w => FolderWords.Contains(name, w));

    private static ModTraits FromFiles(ModTraits traits, IReadOnlyCollection<string> files, Func<string, string?>? emoteOf)
    {
        // Primero lo que se ve: una pose con su sonido y su efecto sigue siendo una pose.
        var animations = files.Where(f => f.StartsWith("chara/human/", StringComparison.Ordinal) && f.EndsWith(".pap", StringComparison.Ordinal)).ToList();
        var seated = animations.Select(f => SeatedPose().Match(f)).Where(m => m.Success)
            .Select(m => m.Groups[1].Value switch { "s" => "Sit", "j" => "Sit on Ground", _ => "Doze" }).Distinct().Order().ToArray();
        if (seated.Length > 0) return As(traits, ModKind.Emotes, seated);
        if (animations.Any(Idle().IsMatch)) return As(traits, ModKind.Idles);
        if (animations.Any(BattlePose().IsMatch)) return As(traits, ModKind.BattlePoses);
        var effects = files.Select(f => EmoteEffect().Match(f)).Where(m => m.Success).Select(m => emoteOf?.Invoke($"emote_sp/sp{m.Groups[1].Value}"))
            .OfType<string>().Distinct().Order().ToArray();
        if (effects.Length > 0) return As(traits, ModKind.Emotes, effects);
        if (Any("chara/action/")) return As(traits, ModKind.Actions);
        if (animations.Count > 0) return As(traits, ModKind.Animations);
        if (Any("chara/monster/") || Any("chara/demihuman/")) return As(traits, ModKind.Npcs);
        if (Any("bg/") || Any("bgcommon/")) return As(traits, ModKind.World);
        if (Any("music/")) return As(traits, ModKind.Music);
        if (files.Any(f => f.StartsWith("chara/weapon/", StringComparison.Ordinal) && f.Contains("/vfx/")) && !Any("vfx/")) return As(traits, ModKind.Weapons);
        if (Any("vfx/")) return As(traits, ModKind.Vfx);
        return Any("sound/") ? As(traits, ModKind.Sounds) : traits;

        bool Any(string start) => files.Any(f => f.StartsWith(start, StringComparison.Ordinal));
    }
}
