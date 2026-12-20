using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using UlaspModOrganizer.Sorting;

namespace UlaspModOrganizer.Windows;

// Pestaña Rules: a qué carpeta va cada tipo de mod. Se edita una copia y solo se guarda con el botón.
public sealed partial class MainWindow
{
    private List<SortRule> draft = [];
    private readonly RowDrag ruleDrag = new();
    private static readonly RowDrag WordDrag = new(); // solo puede haber una lista de palabras abierta

    private bool RulesChanged { get; set; }

    // La lista de Sort ya no vale: se vuelve a calcular.
    public void RulesWereChanged() => rescan = scanned;

    private void ResetRuleDraft()
    {
        draft = config.Rules!.Select(r => r.Clone()).ToList();
        words = new(config.Words, StringComparer.OrdinalIgnoreCase);
        RulesChanged = false;
    }

    private bool scrollRulesUp;

    // Arriba, lo que es de los presets; abajo, lo que es de las reglas.
    private void DrawRules()
    {
        DrawPresetBar();
        ImGui.Separator();
        Wrapped(Theme.TextSoft, "The first rule that matches a mod decides its folder, so put the specific ones on top. "
            + "Mods already in a subfolder of that folder are left alone.");
        if (!config.NsfwRules && draft.Any(r => r.AdultOnly))
            Wrapped(Theme.Warn, "NSFW rules are off, so the ones in this list do nothing. Turn them on in Settings.");
        if (draft.Any(r => !r.IsComplete)) Wrapped(Theme.Warn, "Rules marked with ! are ignored.");

        var footer = ImGui.GetFrameHeightWithSpacing() + ImGui.GetStyle().ItemSpacing.Y;
        DrawRuleTable(new Vector2(0, -footer));

        DrawAddRule();
        if (!RulesChanged) return;
        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        Colored(Theme.Warn, "Unsaved changes");
        ImGui.SameLine();
        // A la derecha, pero nunca encima de lo que hay a la izquierda.
        ImGui.SetCursorPosX(Math.Max(ImGui.GetCursorPosX(), RightEdge(ButtonWidth("Discard") + ButtonWidth("Save changes") + ImGui.GetStyle().ItemSpacing.X)));
        if (ImGui.Button("Discard"))
            Ask(new Question("Discard changes?", "Discard", ResetRuleDraft,
                [(Theme.Text, "The rules go back to the last ones you saved. What you changed since then is lost.")]));
        ImGui.SameLine();
        if (Theme.PrimaryButton("Save changes")) SaveRules();
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(OwnPreset is { } own ? $"Saves the rules in \"{own.Name}\" and starts using them." : "The default preset can't be changed, so this saves your rules as a new one.");
    }

    private void DrawAddRule()
    {
        if (ImGui.Button("+ Add rule")) ImGui.OpenPopup("##addRule");
        using var popup = ImRaii.Popup("##addRule");
        if (!popup) return;
        if (ImGui.Selectable("Empty rule")) AddRule(new SortRule());
        if (config.NsfwRules)
        {
            if (ImGui.Selectable("NSFW rule")) AddRule(new SortRule { Kind = ModKind.Emotes, Folder = "Emotes/NSFW", AdultOnly = true });
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Keeps adult animations in their own folder. You can change the folder.");
        }
        var missing = SortRule.Missing(draft).Count;
        if (missing == 0) return;
        if (ImGui.Selectable($"Missing types ({missing})"))
        {
            SortRule.AddMissing(draft);
            RulesChanged = true;
        }
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Adds a rule for each type of mod that has none. Your rules don't change.");
    }

    // Va la primera, para que las generales no se queden antes con sus mods.
    private void AddRule(SortRule rule)
    {
        draft.Insert(0, rule);
        RulesChanged = scrollRulesUp = true;
    }

    private void DrawRuleTable(Vector2 size)
    {
        using var padding = ImRaii.PushStyle(ImGuiStyleVar.CellPadding, Theme.TableCellPadding);
        // La columna NSFW solo aparece si está activado, o si ya hay reglas de ese tipo.
        var nsfw = config.NsfwRules || draft.Any(r => r.AdultOnly);
        using var table = ImRaii.Table("##rules", nsfw ? 7 : 6, Theme.TableFlags, size);
        if (!table) return;
        var frame = ImGui.GetFrameHeight();
        var gap = ImGui.GetStyle().ItemSpacing.X;
        ImGui.TableSetupColumn("Order", ImGuiTableColumnFlags.WidthFixed, 3 * frame + 2 * gap);
        ImGui.TableSetupColumn("Type of mod", ImGuiTableColumnFlags.WidthStretch, 3);
        ImGui.TableSetupColumn("Name, author or tag", ImGuiTableColumnFlags.WidthStretch, 3);
        if (nsfw) ImGui.TableSetupColumn("NSFW", ImGuiTableColumnFlags.WidthFixed, Math.Max(frame, ImGui.CalcTextSize("NSFW").X));
        ImGui.TableSetupColumn("Folder", ImGuiTableColumnFlags.WidthStretch, 4);
        ImGui.TableSetupColumn("Subfolders", ImGuiTableColumnFlags.WidthStretch, 2);
        ImGui.TableSetupColumn("##remove", ImGuiTableColumnFlags.WidthFixed, IconWidth);
        string[] kind = nsfw ? ["NSFW"] : [];
        Theme.TableHeaders(["Order", "Type of mod", "Name, author or tag", .. kind, "Folder", "Subfolders", "##remove"]);

        // Los cambios de orden se hacen al final: mover filas mientras se dibujan confundiría a ImGui.
        (int From, int To)? move = null;
        int? remove = null;
        if (scrollRulesUp) ImGui.SetScrollY(0);
        scrollRulesUp = false;
        ruleDrag.Begin();
        for (var i = 0; i < draft.Count; i++)
        {
            using var id = ImRaii.PushId(i);
            var rule = draft[i];
            ImGui.TableNextRow();
            if (ruleDrag.IsDragging(i)) ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg0, ImGui.GetColorU32(Theme.PanelActive));
            ImGui.TableNextColumn();
            ruleDrag.Handle(i);
            ImGui.SameLine();
            using (ImRaii.Disabled(i == 0))
                if (ImGui.ArrowButton("##up", ImGuiDir.Up)) move = (i, i - 1);
            ImGui.SameLine();
            using (ImRaii.Disabled(i == draft.Count - 1))
                if (ImGui.ArrowButton("##down", ImGuiDir.Down)) move = (i, i + 1);

            ImGui.TableNextColumn();
            ImGui.SetNextItemWidth(-1);
            DrawKind(rule);

            ImGui.TableNextColumn();
            ImGui.SetNextItemWidth(-1);
            DrawWords(rule);

            if (nsfw)
            {
                ImGui.TableNextColumn();
                DrawNsfwCheckbox(rule);
            }

            ImGui.TableNextColumn();
            ImGui.SetNextItemWidth(rule.IsComplete ? -1 : -(ImGui.CalcTextSize("!").X + gap));
            var folder = rule.Folder;
            if (Theme.Input("##folder", "Folder/Subfolder", ref folder, 200))
            {
                rule.Folder = folder;
                RulesChanged = true;
            }
            if (!rule.IsComplete)
            {
                ImGui.SameLine();
                Colored(Theme.Warn, "!");
                if (ImGui.IsItemHovered()) ImGui.SetTooltip("Choose a folder, and a type, a word or NSFW.");
            }

            ImGui.TableNextColumn();
            ImGui.SetNextItemWidth(-1);
            DrawSubfolders(rule);

            ImGui.TableNextColumn();
            if (IconButton(FontAwesomeIcon.Trash, "remove", "Remove this rule")) remove = i;
        }

        move ??= ruleDrag.End(i => $"{KindLabel(draft[i].Kind)}: {draft[i].Folder}");
        if (move is { } m) ListOrder.Move(draft, m.From, m.To);
        if (remove is { } r) draft.RemoveAt(r);
        if (move is not null || remove is not null) RulesChanged = true;
    }

    private void DrawNsfwCheckbox(SortRule rule)
    {
        CenterCheckbox();
        var adult = rule.AdultOnly;
        using (ImRaii.Disabled(!config.NsfwRules))
            if (ImGui.Checkbox("##adult", ref adult))
            {
                rule.AdultOnly = adult;
                if (!adult) rule.FolderPerPose = false;
                RulesChanged = true;
            }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Only for mods that look NSFW: by their name, author, tags, files or description,\nor because you already have mods by the same author in this rule's folder.\nAdd words to the rule to include more mods, or to leave some out.\nPut it above the normal rule for the same type.");
    }

    // Una lista desplegable con casillas: en qué subcarpetas se reparten los mods de la regla.
    private void DrawSubfolders(SortRule rule)
    {
        var chosen = new List<string>();
        if (rule.FolderPerAuthor) chosen.Add("Author");
        if (rule.PacksApart) chosen.Add("Packs");
        if (rule.FolderPerJob) chosen.Add("Job");
        if (rule.SinglesApart) chosen.Add("Single");
        if (rule.FolderPerBody) chosen.Add("Body");
        if (rule.FolderPerPose) chosen.Add("Pose");
        if (rule.FolderPerEmote) chosen.Add("Emote");
        using var combo = ImRaii.Combo("##subfolders", chosen.Count == 0 ? "None" : string.Join(", ", chosen), ImGuiComboFlags.HeightLargest);
        if (!combo) return;

        var perAuthor = rule.FolderPerAuthor;
        if (ImGui.Checkbox("One per author", ref perAuthor))
        {
            rule.FolderPerAuthor = perAuthor;
            RulesChanged = true;
        }
        if (rule.Kind == ModKind.Emotes)
        {
            var perEmote = rule.FolderPerEmote;
            if (ImGui.Checkbox("One per emote", ref perEmote))
            {
                rule.FolderPerEmote = perEmote;
                RulesChanged = true;
            }
        }
        if (rule.Kind == ModKind.Emotes) DrawPacks(rule);
        if (SortRule.CanSplitByJob(rule.Kind))
        {
            var perJob = rule.FolderPerJob;
            if (ImGui.Checkbox("One per job", ref perJob))
            {
                rule.FolderPerJob = perJob;
                RulesChanged = true;
            }
        }
        if (rule.Kind == ModKind.Clothes) DrawClothesSubfolders(rule);
        if (!rule.AdultOnly || rule.Kind != ModKind.Emotes) return;

        var perPose = rule.FolderPerPose;
        if (ImGui.Checkbox("One per pose", ref perPose))
        {
            rule.FolderPerPose = perPose;
            if (perPose && rule.Poses.Trim().Length == 0) rule.Poses = FolderWords.DefaultPoses;
            RulesChanged = true;
        }
        if (!rule.FolderPerPose) return;
        var poses = rule.Poses;
        if (DrawFolderWords("poses", "Pose", ref poses, FolderWords.DefaultPoses))
        {
            rule.Poses = poses;
            RulesChanged = true;
        }
        Colored(Theme.TextSoft, "Looks for these words in the mod's name.");
        Colored(Theme.TextSoft, "Priority goes from top to bottom. For example, \"Leg Up Doggy\" matches two poses,");
        Colored(Theme.TextSoft, "so it goes to the one that is higher in the list. Drag them or use the arrows.");
    }

    private void DrawPacks(SortRule rule)
    {
        var apart = rule.PacksApart;
        if (ImGui.Checkbox("Big packs apart", ref apart))
        {
            rule.PacksApart = apart;
            RulesChanged = true;
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Mods with lots of animations can't be split, so they go whole to their own subfolder,\nwithout looking at their author, pose or emote.");
        if (!rule.PacksApart) return;

        ImGui.SameLine();
        ImGui.SetNextItemWidth(140 * ImGuiHelpers.GlobalScale);
        var folder = rule.PacksFolder;
        if (Theme.Input("##packs", "Subfolder", ref folder, 100))
        {
            rule.PacksFolder = folder;
            RulesChanged = true;
        }
        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        Colored(Theme.TextSoft, "from");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(50 * ImGuiHelpers.GlobalScale);
        var size = rule.PackSize;
        if (ImGui.InputInt("animations or##packSize", ref size, 0))
        {
            rule.PackSize = Math.Clamp(size, SortRule.MinPackSize, SortRule.MaxPackSize);
            RulesChanged = true;
        }
        ImGui.SameLine();
        ImGui.SetNextItemWidth(50 * ImGuiHelpers.GlobalScale);
        var emotes = rule.PackEmotes;
        if (ImGui.InputInt("emotes##packEmotes", ref emotes, 0))
        {
            rule.PackEmotes = Math.Clamp(emotes, SortRule.MinPackSize, SortRule.MaxPackSize);
            RulesChanged = true;
        }
    }

    private void DrawClothesSubfolders(SortRule rule)
    {
        var apart = rule.SinglesApart;
        if (ImGui.Checkbox("Single pieces apart", ref apart))
        {
            rule.SinglesApart = apart;
            RulesChanged = true;
        }
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Mods that only change one piece (just shoes, just a top...) go to their own subfolder.");
        if (rule.SinglesApart)
        {
            ImGui.SameLine();
            ImGui.SetNextItemWidth(180 * ImGuiHelpers.GlobalScale);
            var folder = rule.SinglesFolder;
            if (Theme.Input("##singles", "Subfolder", ref folder, 100))
            {
                rule.SinglesFolder = folder;
                RulesChanged = true;
            }
        }

        var perBody = rule.FolderPerBody;
        if (ImGui.Checkbox("One per body type", ref perBody))
        {
            rule.FolderPerBody = perBody;
            if (perBody && rule.Bodies.Trim().Length == 0) rule.Bodies = FolderWords.DefaultBodies;
            RulesChanged = true;
        }
        if (!rule.FolderPerBody) return;
        var bodies = rule.Bodies;
        if (DrawFolderWords("bodies", "Body", ref bodies, FolderWords.DefaultBodies))
        {
            rule.Bodies = bodies;
            RulesChanged = true;
        }
        Colored(Theme.TextSoft, "Looks for these words in the mod's name, tags and options.");
        Colored(Theme.TextSoft, "Priority goes from top to bottom. For example, if a mod has options for LaRue and Rue,");
        Colored(Theme.TextSoft, "it goes to the one that is higher in the list. Drag them or use the arrows.");
    }

    // Lista de carpetas con sus palabras, en orden de prioridad. Solo cambia la copia en memoria: se guarda con Save rules.
    private static bool DrawFolderWords(string id, string label, ref string text, string defaults)
    {
        using var pushed = ImRaii.PushId(id);
        var lines = text.Split('\n').Select(l => l.TrimEnd('\r').Split(':', 2)).Select(p => (Folder: p[0], Words: p.Length > 1 ? p[1].TrimStart() : "")).ToList();
        var changed = false;
        (int From, int To)? move = null;
        int? remove = null;
        var scale = ImGuiHelpers.GlobalScale;
        var height = Math.Min(lines.Count, 8) * ImGui.GetFrameHeightWithSpacing() + 2 * ImGui.GetStyle().WindowPadding.Y;
        using (var list = ImRaii.Child("##list", new Vector2(580 * scale, height), true))
            if (list)
            {
                WordDrag.Begin();
                for (var i = 0; i < lines.Count; i++)
                {
                    using var row = ImRaii.PushId(i);
                    WordDrag.Handle(i);
                    ImGui.SameLine();
                    using (ImRaii.Disabled(i == 0))
                        if (ImGui.ArrowButton("##up", ImGuiDir.Up)) move = (i, i - 1);
                    ImGui.SameLine();
                    using (ImRaii.Disabled(i == lines.Count - 1))
                        if (ImGui.ArrowButton("##down", ImGuiDir.Down)) move = (i, i + 1);
                    ImGui.SameLine();
                    ImGui.SetNextItemWidth(120 * scale);
                    var (folder, found) = lines[i];
                    if (Theme.Input("##folder", label, ref folder, 60))
                    {
                        lines[i] = (folder.Replace(':', ' '), found);
                        changed = true;
                    }
                    ImGui.SameLine();
                    // Lo que sobre después de dejar sitio al botón: así nunca queda cortado, haya barra de desplazamiento o no.
                    ImGui.SetNextItemWidth(-(IconWidth + ImGui.GetStyle().ItemSpacing.X));
                    if (Theme.Input("##words", "words, separated by commas", ref found, 200))
                    {
                        lines[i] = (lines[i].Folder, found);
                        changed = true;
                    }
                    ImGui.SameLine();
                    if (IconButton(FontAwesomeIcon.Trash, "remove", "Remove")) remove = i;
                }
                move ??= WordDrag.End(i => lines[i].Folder);
            }

        if (move is { } m) ListOrder.Move(lines, m.From, m.To);
        if (remove is { } r) lines.RemoveAt(r);
        changed |= move is not null || remove is not null;
        if (ImGui.Button("Add"))
        {
            lines.Add(("", ""));
            changed = true;
        }
        ImGui.SameLine();
        var reset = ImGui.Button("Default list");
        if (reset) text = defaults;
        else if (changed) text = string.Join('\n', lines.Select(l => $"{l.Folder}: {l.Words}"));
        return changed || reset;
    }

    private SortedSet<string> words = new(StringComparer.OrdinalIgnoreCase); // las que se pueden elegir aunque ninguna regla las use
    private string newWord = "";

    private SortedSet<string> KnownWords() => new(words.Concat(draft.SelectMany(r => r.Words.Concat(r.Excluded))), StringComparer.OrdinalIgnoreCase);

    private static string WordsLabel(SortRule rule)
    {
        if (rule.Words.Count + rule.Excluded.Count == 0) return "Anything";
        var parts = new List<string>();
        if (rule.Words.Count > 0) parts.Add((rule.WordsAdd ? "Also: " : "") + string.Join(", ", rule.Words));
        if (rule.Excluded.Count > 0) parts.Add($"Not: {string.Join(", ", rule.Excluded)}");
        return string.Join(" | ", parts);
    }

    // Lista desplegable: crear palabras y marcar las que esta regla busca o excluye. Las palabras se comparten entre todas las reglas.
    private void DrawWords(SortRule rule)
    {
        var preview = WordsLabel(rule);
        using var combo = ImRaii.Combo("##words", preview, ImGuiComboFlags.HeightLargest);
        if (!combo)
        {
            if (ImGui.IsItemHovered() && preview != "Anything") ImGui.SetTooltip(preview);
            return;
        }
        if (ImGui.IsWindowAppearing()) newWord = "";

        var gap = ImGui.GetStyle().ItemSpacing.X;
        var width = 440 * ImGuiHelpers.GlobalScale;
        ImGui.SetNextItemWidth(width - ButtonWidth("Include") - ButtonWidth("Exclude") - 2 * gap);
        var enter = Theme.Input("##newWord", "New word...", ref newWord, 100, ImGuiInputTextFlags.EnterReturnsTrue);
        var add = newWord.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(w => w.Any(char.IsLetterOrDigit)).ToList();
        using (ImRaii.Disabled(add.Count == 0))
        {
            ImGui.SameLine();
            var include = ImGui.Button("Include") || enter;
            ImGui.SameLine();
            var exclude = ImGui.Button("Exclude");
            if ((include || exclude) && add.Count > 0)
            {
                foreach (var word in add) SetWord(rule, word, !exclude, exclude);
                newWord = "";
            }
        }

        Colored(Theme.TextSoft, "Looks in the mod's name, author and tags (yours and the author's).");
        if (rule.AdultOnly || rule.Kind is not (ModKind.Any or ModKind.Other))
        {
            Colored(Theme.TextSoft, (rule.AdultOnly, rule.OnlyWords) switch
            {
                (true, true) => "Include: only takes NSFW mods that have one of these words.",
                (true, false) => "Include: these always count as NSFW, along with the detected ones.",
                (false, true) => $"Include: only takes \"{KindLabel(rule.Kind)}\" mods that have one of these words.",
                (false, false) => "Include: also takes mods of any type that have one of these words.",
            });
            var only = rule.OnlyWords;
            if (ImGui.Checkbox("Only mods with the included words", ref only))
            {
                rule.OnlyWords = only;
                RulesChanged = true;
            }
        }
        else Colored(Theme.TextSoft, "Include: the mod needs at least one of these words.");
        Colored(Theme.TextSoft, "Exclude: this rule skips the mod, and the next rules decide.");

        var known = KnownWords();
        if (known.Count > 0) DrawWordTable(rule, known, width);
    }

    private void DrawWordTable(SortRule rule, SortedSet<string> known, float width)
    {
        using var padding = ImRaii.PushStyle(ImGuiStyleVar.CellPadding, Theme.TableCellPadding);
        var rowHeight = ImGui.GetFrameHeight() + 2 * Theme.TableCellPadding.Y;
        using var table = ImRaii.Table("##list", 4, Theme.TableFlags, new Vector2(width, (Math.Min(known.Count, 8) + 1) * rowHeight));
        if (!table) return;
        ImGui.TableSetupColumn("Word", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("Include", ImGuiTableColumnFlags.WidthFixed, ImGui.CalcTextSize("Include").X);
        ImGui.TableSetupColumn("Exclude", ImGuiTableColumnFlags.WidthFixed, ImGui.CalcTextSize("Exclude").X);
        ImGui.TableSetupColumn("##remove", ImGuiTableColumnFlags.WidthFixed, IconWidth);
        Theme.TableHeaders("Word", "Include", "Exclude", "##remove");
        foreach (var word in known)
        {
            using var id = ImRaii.PushId(word);
            var include = Has(rule.Words, word);
            var exclude = Has(rule.Excluded, word);
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(word);
            ImGui.TableNextColumn();
            CenterCheckbox();
            if (ImGui.Checkbox("##include", ref include)) SetWord(rule, word, include, false);
            ImGui.TableNextColumn();
            CenterCheckbox();
            if (ImGui.Checkbox("##exclude", ref exclude)) SetWord(rule, word, false, exclude);
            ImGui.TableNextColumn();
            if (draft.Any(r => Has(r.Words, word) || Has(r.Excluded, word))) continue; // alguna regla la usa
            if (!IconButton(FontAwesomeIcon.Trash, "remove", "Remove this word")) continue;
            words.Remove(word);
            RulesChanged = true;
        }
    }

    private static bool Has(List<string> list, string word) => list.Contains(word, StringComparer.OrdinalIgnoreCase);

    private static void CenterCheckbox() =>
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + Math.Max(0, (ImGui.GetContentRegionAvail().X - ImGui.GetFrameHeight()) / 2));

    // Una palabra no puede incluir y excluir a la vez.
    private void SetWord(SortRule rule, string word, bool include, bool exclude)
    {
        words.Add(word); // si se desmarca, sigue en la lista
        rule.Words.RemoveAll(w => w.Equals(word, StringComparison.OrdinalIgnoreCase));
        rule.Excluded.RemoveAll(w => w.Equals(word, StringComparison.OrdinalIgnoreCase));
        if (include) rule.Words.Add(word);
        if (exclude) rule.Excluded.Add(word);
        RulesChanged = true;
    }

    // Los tipos concretos, justo debajo del general que los incluye.
    private static readonly ModKind[] KindsInOrder =
    [
        ModKind.Any, ModKind.Clothes, ModKind.Accessories, ModKind.Weapons, ModKind.Hair, ModKind.Face, ModKind.Sculpts, ModKind.Makeup, ModKind.Eyes,
        ModKind.Body, ModKind.Skins, ModKind.Tattoos, ModKind.EarsAndTails, ModKind.Emotes, ModKind.Idles, ModKind.BattlePoses, ModKind.Animations,
        ModKind.Actions, ModKind.Vfx, ModKind.Companions, ModKind.Npcs, ModKind.Music, ModKind.Sounds, ModKind.World, ModKind.Interface, ModKind.Other,
    ];

    private static string KindLabel(ModKind kind) => kind switch
    {
        ModKind.Any => "Any type",
        ModKind.Face => "Face (everything)",
        ModKind.Body => "Body (everything)",
        _ => Sorter.Label(kind),
    };

    private void DrawKind(SortRule rule)
    {
        using var combo = ImRaii.Combo("##kind", KindLabel(rule.Kind), ImGuiComboFlags.HeightLarge);
        if (!combo) return;
        foreach (var kind in KindsInOrder)
            if (ImGui.Selectable(KindLabel(kind), kind == rule.Kind) && kind != rule.Kind)
            {
                rule.Kind = kind;
                if (kind != ModKind.Emotes) rule.FolderPerEmote = rule.FolderPerPose = rule.PacksApart = false;
                if (!SortRule.CanSplitByJob(kind)) rule.FolderPerJob = false;
                if (kind != ModKind.Clothes) rule.FolderPerBody = rule.SinglesApart = false;
                RulesChanged = true;
            }
    }
}
