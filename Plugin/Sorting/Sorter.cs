namespace UlaspModOrganizer.Sorting;

// Lo que se propone para un mod. Target null: ninguna regla sirve y el jugador elige.
// Choices: subcarpetas posibles cuando cambia varios emotes o es de varios jobs. Nsfw: lo eligió una regla NSFW.
public sealed record Proposal(ModEntry Mod, string? Target, bool Sure, string Reason, bool Nsfw = false)
{
    public IReadOnlyList<string> Choices { get; init; } = [];
}

public static class Sorter
{
    // Lo que suele cambiar una animación NSFW: muchas usan acciones de un job o solo traen el efecto o el sonido.
    private static readonly ModKind[] AnimationKinds =
        [ModKind.Emotes, ModKind.Actions, ModKind.Idles, ModKind.BattlePoses, ModKind.Animations, ModKind.Vfx, ModKind.Sounds, ModKind.Weapons];

    // Solo devuelve los mods que habría que mover o decidir; los que ya están en su sitio no salen.
    // adults null: las reglas NSFW están apagadas.
    public static List<Proposal> Propose(IEnumerable<ModEntry> mods, IReadOnlyDictionary<string, ModTraits> traits,
        IReadOnlyList<SortRule> rules, FolderBook folders, IReadOnlyDictionary<string, ModInfo>? infos = null, AdultFinder? adults = null)
    {
        var poses = rules.Where(r => r.FolderPerPose).ToDictionary(r => r, r => new FolderWords(r.Poses));
        var bodies = rules.Where(r => r.FolderPerBody).ToDictionary(r => r, r => new FolderWords(r.Bodies));
        var result = new List<Proposal>();
        foreach (var mod in mods.OrderBy(m => m.Name, StringComparer.OrdinalIgnoreCase))
            if (Propose(mod, traits.GetValueOrDefault(mod.Directory, ModTraits.Unknown)) is { } proposal)
                result.Add(proposal);
        return result;

        Proposal? Propose(ModEntry mod, ModTraits traits)
        {
            var info = infos?.GetValueOrDefault(mod.Directory);
            var author = info?.Author.Trim() ?? "";
            var texts = new ModText([mod.Name, author], [.. info?.Tags ?? [], .. info?.OwnTags ?? []]);
            AdultSign? sign = null;
            SortRule? rule;
            // Lo que ya está en una carpeta NSFW solo puede ir más adentro: otra regla no debe sacarlo y mezclarlo con los demás.
            var home = rules.Where(r => r is { AdultOnly: true, IsComplete: true } && ModPath.IsInside(mod.Path, folders.Resolve(r.Folder))).ToList();
            // Salvo que el jugador haya dicho que no es NSFW o lo excluya con una palabra: entonces ahí no pinta nada.
            var misplaced = home.Count > 0 && (adults?.IsException(mod) == true || home.All(r => r.Excludes(texts)));
            if (misplaced) home = [];
            if (home.Count > 0)
            {
                rule = adults is null ? null : home.Find(r => r.Matches(texts, traits));
                if (rule is null) return null;
                sign = new AdultSign(true, $"Already in {folders.Resolve(rule.Folder)}.");
            }
            else
                rule = rules.FirstOrDefault(r => r.Kind != ModKind.Other && Fits(r));
            if (rule is null && rules.FirstOrDefault(r => r is { Kind: ModKind.Other, AdultOnly: false } && Fits(r)) is { } rest)
            {
                // Los sueltos van sin preguntar; los que el jugador ya puso en una carpeta, no.
                var last = folders.Resolve(rest.Folder);
                return ModPath.IsInside(mod.Path, last) ? null
                    : new Proposal(mod, last, ModPath.Folder(mod.Path).Length == 0, traits.Main is null ? "Can't tell what this mod changes." : $"No rule for {Describe(traits)}.");
            }
            if (rule is null)
                return new Proposal(mod, null, false, traits.Main is null ? "Can't tell what this mod changes." : $"No rule for {Describe(traits)}.");

            var folder = folders.Resolve(rule.Folder);
            var target = folder;
            List<string> choices = [];
            var byName = rule.Kind == ModKind.Any || rule.AddsByWord(texts) || rule.AddsByTag(texts);
            var sure = byName || traits.Sure || (rule.AdultOnly && traits.Kinds.All(AnimationKinds.Contains));
            var reason = byName && rule.HasWord(texts) ? $"Name or author contains \"{string.Join("\" or \"", rule.Words)}\"."
                : byName && rule.HasTag(texts) ? $"Has the tag \"{string.Join("\" or \"", rule.Tags)}\"."
                : traits.Sure ? Describe(traits) : $"Changes several things: {Describe(traits)}.";

            if (!byName && traits.Detail is { } detail && rule.Kind == detail.Kind) (sure, reason) = (detail.Sure, detail.Reason);

            // Un pack no se puede repartir: va entero a su carpeta, sin mirar autor, postura ni emote.
            var animations = Math.Max(traits.Animations, traits.Emotes.Count);
            var packs = rule is { Kind: ModKind.Emotes, PacksApart: true } && (animations >= rule.PackSize || traits.Emotes.Count >= rule.PackEmotes) ? ModPath.CleanFolder(rule.PacksFolder) : "";
            if (packs.Length > 0)
            {
                // Si estaba en la carpeta de uno de sus emotes, sale de ahí.
                misplaced |= traits.Emotes.Any(e => ModPath.Folder(mod.Path).Equals(folders.Resolve($"{folder}/{e.Replace('/', '-')}"), StringComparison.OrdinalIgnoreCase));
                target = folders.Resolve($"{target}/{packs}");
                if (sure) reason = traits.Emotes.Count >= rule.PackEmotes ? $"Pack with {traits.Emotes.Count} emotes." : $"Pack with {animations} animations.";
            }

            // Las subcarpetas van en este orden: autor, pieza suelta o cuerpo, postura, emote.
            if (packs.Length == 0 && rule.FolderPerAuthor && author.Length > 0) target = folders.Resolve($"{target}/{author.Replace('/', '-')}");
            if (rule is { Kind: ModKind.Clothes, SinglesApart: true } && traits.Pieces == 1 && ModPath.CleanFolder(rule.SinglesFolder) is { Length: > 0 } singles)
            {
                target = folders.Resolve($"{target}/{singles}");
                if (sure) reason = "Only changes one piece.";
            }
            else if (rule is { Kind: ModKind.Clothes, FolderPerBody: true })
            {
                // Casi nunca está en el nombre: suele ser una de las opciones del mod. La descripción a veces solo lo menciona.
                if (bodies[rule].Find([mod.Name, .. info?.Tags ?? [], .. info?.OwnTags ?? [], .. info?.Options ?? []]) is { } body)
                {
                    target = folders.Resolve($"{target}/{body}");
                    if (sure) reason = $"Made for {body}.";
                }
                else if (bodies[rule].Find(info?.Description ?? "") is { } maybe)
                {
                    target = folders.Resolve($"{target}/{maybe}");
                    sure = false;
                    reason = $"Maybe for {maybe}: only its description says it.";
                }
            }
            if (packs.Length == 0 && rule is { AdultOnly: true, FolderPerPose: true } && poses[rule].Find(mod.Name) is { } pose) target = folders.Resolve($"{target}/{pose}");
            if (rule.FolderPerJob && SortRule.CanSplitByJob(rule.Kind) && traits.Jobs.Count > 0)
            {
                // Si el jugador ya usa las siglas (NIN), se respetan.
                string ForJob(Job job) => folders.Resolve($"{target}/{(folders.Exists(folders.Resolve($"{target}/{job.Short}")) ? job.Short : job.Name)}");
                if (traits.Jobs.Count > 1)
                {
                    sure = false;
                    reason = $"For several jobs: {string.Join(", ", traits.Jobs.Select(j => j.Name))}.";
                    choices = traits.Jobs.Select(ForJob).ToList();
                }
                else
                {
                    target = ForJob(traits.Jobs[0]);
                    if (sure) reason = $"{Label(rule.Kind)} for {traits.Jobs[0].Name}.";
                }
            }
            if (packs.Length == 0 && rule.FolderPerEmote && traits.Emotes.Count == 1)
            {
                target = folders.Resolve($"{target}/{traits.Emotes[0].Replace('/', '-')}");
                if (sure) reason = $"Emote: {traits.Emotes[0]}";
            }
            else if (packs.Length == 0 && rule.FolderPerEmote && traits.Emotes.Count > 1)
            {
                sure = false;
                choices = traits.Emotes.Select(e => folders.Resolve($"{target}/{e.Replace('/', '-')}")).ToList();
                reason = $"Changes {traits.Emotes.Count} emotes: {string.Join(", ", traits.Emotes)}.";
            }

            if (rule.AdultOnly && sign is not null)
            {
                // Aquí lo que hay que confirmar es si es NSFW.
                sure = sign.Sure && sure;
                reason = sign.Sure && !sure ? $"{sign.Reason} {reason}" : sign.Reason;
            }

            // Ya está en su carpeta o en una subcarpeta que eligió el jugador (Clothes/Rue): se respeta.
            // Sí puede bajar más desde donde está (Mittens → Mittens/Doggy), y si falta elegir su subcarpeta, se pregunta.
            var current = ModPath.Folder(mod.Path);
            var inPlace = current.Equals(target, StringComparison.OrdinalIgnoreCase)
                ? choices.Count == 0
                : ModPath.IsInside(current, folder) && !ModPath.IsInside(target, current) && !misplaced;
            return inPlace ? null : new Proposal(mod, target, sure, reason, rule.AdultOnly) { Choices = choices };

            bool Fits(SortRule r)
            {
                if (!r.AdultOnly) return r.Matches(texts, traits);
                if (r.Matches(texts, traits)) return (sign = Sign(r)) is not null;
                // Las reglas NSFW de emotes también recogen otras animaciones, pero solo si está claro que son NSFW.
                return r.Kind == ModKind.Emotes && traits.Main is { } main && main != ModKind.Weapons && AnimationKinds.Contains(main)
                    && r.Matches(texts, traits with { Main = ModKind.Emotes }) && (sign = Sign(r)) is { Sure: true };
            }

            AdultSign? Sign(SortRule r)
            {
                if (adults is null || adults.IsException(mod)) return null;
                if (r.MarksAdult(texts)) return new AdultSign(true, "Has one of the words or tags of your NSFW rule.");
                var found = adults.Check(mod, folders.Resolve(r.Folder));
                return found is not { Sure: true } && traits.AdultFile is { } file ? new AdultSign(true, $"One of its files is called \"{file}\".") : found;
            }
        }
    }

    private static string Describe(ModTraits traits) => string.Join(", ", traits.Kinds.Select(Label));

    // La ruta nueva de un mod al cambiar de carpeta: se conserva el nombre propio que le haya puesto el jugador.
    public static string PathIn(string folder, ModEntry mod) =>
        ModPath.Combine(ModPath.CleanFolder(folder),
            ModPath.HasDefaultName(mod.Path, mod.Name) ? ModPath.LeafForName(mod.Name) : ModPath.Leaf(mod.Path));

    public static string Label(ModKind kind) => kind switch
    {
        ModKind.EarsAndTails => "Ears and tails",
        ModKind.Companions => "Mounts and minions",
        ModKind.BattlePoses => "Battle poses",
        ModKind.Animations => "Other animations",
        ModKind.Npcs => "NPCs and pets",
        ModKind.Sounds => "Sounds and voices",
        ModKind.Vfx => "VFX",
        ModKind.World => "World and housing",
        ModKind.Other => "Everything else",
        _ => kind.ToString(),
    };
}
