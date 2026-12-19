using System.Text.RegularExpressions;

namespace UlaspModOrganizer.Sorting;

// Un tipo más concreto que "cara" o "cuerpo". Sure false: puede ser otra cosa y decide el jugador.
public sealed record LookDetail(ModKind Kind, bool Sure, string Reason);

// Distingue sculpts, maquillaje, ojos, pieles y tattoos por los archivos del juego que cambian.
public static partial class LookClassifier
{
    // Si toca algo de esto, el mod es de otra cosa y la piel o la cara solo la acompañan. e0000 es el cuerpo sin ropa.
    // De la cola y el pelo solo cuentan los modelos: las escamas de Au Ra, por ejemplo, también pintan la cola.
    [GeneratedRegex(@"^chara/(equipment/e(?!0000)|weapon/|monster/|demihuman/|human/c\d+/(obj/(hair|tail|zear)/.*\.mdl$|animation/))|^(vfx|bg|bgcommon|sound)/")]
    private static partial Regex Other();

    [GeneratedRegex(@"obj/face/.*\.mdl$")]
    private static partial Regex FaceModel();

    [GeneratedRegex(@"obj/body/.*\.mdl$|equipment/e0000/.*\.mdl$")]
    private static partial Regex BodyModel();

    [GeneratedRegex(@"_iri[_.]|common/texture/eye/")]
    private static partial Regex Iris();

    [GeneratedRegex(@"obj/face/.*_(fac|etc)[_.].*(tex|mtrl)$|obj/face/.*/texture/(?!.*_iri)|decal_face/")]
    private static partial Regex FaceSkin();

    // Además de las del juego, los cuerpos más usados tienen sus propias rutas (chara/bibo_mid_base.tex).
    [GeneratedRegex(@"obj/body/.*\.tex$|^chara/.*(bibo|gen3|tbse).*\.tex$")]
    private static partial Regex BodySkin();

    private static readonly string[] TattooWords = ["tattoo", "tat", "tats"];

    public static LookDetail? Classify(IReadOnlyCollection<string> files, string name, ModInfo? info)
    {
        if (files.Count == 0 || files.Any(Other().IsMatch)) return null;
        var face = files.Any(FaceSkin().IsMatch);
        var body = files.Any(BodySkin().IsMatch);
        // Algunas pieles traen también la cara entera: no por eso son un sculpt.
        if (files.Any(FaceModel().IsMatch) && !(face && body)) return new LookDetail(ModKind.Sculpts, true, "Changes the shape of the face.");
        if (files.Any(BodyModel().IsMatch)) return null;

        if (body)
        {
            if (Says([name, .. info?.Tags ?? [], .. info?.OwnTags ?? []], TattooWords)) return new LookDetail(ModKind.Tattoos, true, "Body textures, and it says it is a tattoo.");
            if (face) return new LookDetail(ModKind.Skins, true, "Changes the textures of the face and the body.");
            if (Says([.. info?.Options ?? [], info?.Description ?? ""], TattooWords)) return new LookDetail(ModKind.Tattoos, true, "Body textures, and it says it is a tattoo.");
            if (Says([name, .. info?.Tags ?? [], .. info?.OwnTags ?? []], ["skin"])) return new LookDetail(ModKind.Skins, true, "Body textures, and it says it is a skin.");
            return new LookDetail(ModKind.Tattoos, false, "Only changes body textures: a tattoo or a skin.");
        }
        if (face) return new LookDetail(ModKind.Makeup, true, "Only changes the textures of the face.");
        return files.Any(Iris().IsMatch) ? new LookDetail(ModKind.Eyes, true, "Only changes the eyes.") : null;
    }

    // Añade el detalle a lo que ya se sabe. Los tattoos para Bibo, por ejemplo, Penumbra no los reconoce: aquí pasan a ser "cuerpo".
    public static ModTraits Refine(ModTraits traits, LookDetail? detail)
    {
        if (detail is null || !CanRefine(traits)) return traits;
        var general = detail.Kind is ModKind.Tattoos or ModKind.Skins ? ModKind.Body : ModKind.Face;
        return traits.Main is null ? new ModTraits(general, true, [general], [], 0, detail) : traits with { Detail = detail };
    }

    // La misma animación se repite para cada raza en carpetas distintas: se cuenta una vez por nombre.
    public static int CountAnimations(IEnumerable<string> files) =>
        files.Where(f => f.EndsWith(".pap", StringComparison.Ordinal)).Select(f => f[(f.LastIndexOf('/') + 1)..]).Distinct().Count();

    public static bool CanRefine(ModTraits traits) => traits.Main is null or ModKind.Face or ModKind.Body or ModKind.EarsAndTails;

    private static bool Says(IEnumerable<string> texts, string[] words) => texts.Any(t => words.Any(w => FolderWords.Contains(t, w)));
}
