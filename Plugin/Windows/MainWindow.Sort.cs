using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using UlaspModOrganizer.Sorting;

namespace UlaspModOrganizer.Windows;

// Pestaña Sort: revisar una carpeta, corregir lo que se propone y aplicarlo.
public sealed partial class MainWindow
{
    private const string AllMods = "*";

    private sealed class Row(Proposal proposal)
    {
        public Proposal Proposal { get; } = proposal;
        public string Folder { get; set; } = proposal.Target ?? "";
        public bool On { get; set; } = proposal is { Sure: true, Target: not null };
        public bool Edited { get; set; } // el jugador eligió la carpeta
    }

    private List<Row> rows = [];
    private Func<ModEntry, Proposal?>? proposeAgain; // con lo leído en el último Scan
    private bool scanned;
    private int sortColumn = 1; // 0 marcados, 1 Mod, 2 Now in, 3 Move to
    private bool sortDescending;
    private bool rescan;
    private string search = "";
    private string folderSearch = "";

    // La primera vez se propone "Recent" si existe, que es donde suelen caer los mods importados.
    private string Source => config.Source ?? (folders.Exists("Recent") ? "Recent" : AllMods);

    private static string SourceLabel(string source) => source == AllMods ? "All mods" : FolderLabel(source);

    // Sin reglas no se propone nada: el jugador elige la carpeta de cada mod.
    private bool NoRules => config.Rules!.Count == 0;

    private void DrawSort()
    {
        if (rescan && available)
        {
            rescan = false;
            Scan();
        }

        Wrapped(Theme.TextSoft, "Choose what to check and press Scan. Nothing moves until you press Apply.");
        if (NoRules)
            Wrapped(Theme.TextSoft, "You have no rules, so you choose the folder of each mod in \"Move to\". To get suggestions, add rules or use the sample preset in the Rules tab.");
        DrawSourceAndScan();
        if (!scanned) return;

        var visible = rows.Where(r => search.Length == 0
            || $"{r.Proposal.Mod.Name} {r.Proposal.Mod.Path} {r.Folder}".Contains(search.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        var footer = ImGui.GetFrameHeightWithSpacing() + ImGui.GetStyle().ItemSpacing.Y;
        var size = new Vector2(0, -footer);
        if (visible.Count > 0) DrawRows(visible, size);
        else
            using (var list = ImRaii.Child("##sortList", size, true))
                if (list) Colored(Theme.TextSoft, rows.Count > 0 ? "No matches." : NoRules ? "There are no mods here." : "Everything here is already sorted.");

        if (ImGui.Button("Check all"))
            foreach (var row in visible.Where(r => r.Folder.Length > 0)) row.On = true;
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Checks every mod in the list that has a folder, also the uncertain ones.");
        ImGui.SameLine();
        if (ImGui.Button("Clear"))
            foreach (var row in visible) row.On = false;
        ImGui.SameLine();
        var first = config.UncertainFirst;
        if (ImGui.Checkbox("Uncertain first", ref first))
        {
            config.UncertainFirst = first;
            SortRows();
            Try("save your settings", save);
        }
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Puts the mods without a folder on top, then the uncertain ones (yellow).\nClick a column title to sort by it.");

        var label = $"Apply ({rows.Count(r => r.On)})";
        ImGui.SameLine(RightEdge(ButtonWidth(label)));
        using (ImRaii.Disabled(!available || !rows.Any(r => r.On || r.Proposal.Choices.Count > 0)))
            if (Theme.PrimaryButton($"{label}###applySort")) AskSort();
    }

    private void DrawSourceAndScan()
    {
        ImGui.SetNextItemWidth(220 * ImGuiHelpers.GlobalScale);
        using (var combo = ImRaii.Combo("##source", SourceLabel(Source), ImGuiComboFlags.HeightLarge))
            if (combo)
                foreach (var folder in folders.All.Prepend("").Prepend(AllMods))
                    if (ImGui.Selectable(SourceLabel(folder), folder == Source) && folder != Source)
                    {
                        config.Source = folder;
                        scanned = false;
                        Try("save your settings", save);
                    }
        ImGui.SameLine();
        using (ImRaii.Disabled(!available))
            if (scanned ? ImGui.Button("Scan again") : Theme.PrimaryButton("Scan")) Scan();
        if (!scanned) return;
        ImGui.SameLine();
        ImGui.SetNextItemWidth(-1);
        Theme.Input("##search", "Search mods or folders...", ref search, 200);
    }

    private void Scan() => Try("scan your mods", () =>
    {
        RefreshMods();
        var source = Source;
        var chosen = source == AllMods ? mods : mods.Where(m => ModPath.IsInside(m.Path, source)).ToList();
        var traits = library.ReadTraits(chosen.Select(m => m.Directory).ToHashSet());
        var infos = ReadInfos();
        ReadFileTraits(chosen, traits, infos);
        List<Proposal> Propose(IEnumerable<ModEntry> some) => Sorter.Propose(some, traits, config.Rules!, folders, infos,
            config.NsfwRules ? new AdultFinder(mods, infos, config.NotNsfw) : null);
        proposeAgain = mod => Propose([mod]).FirstOrDefault();
        rows = Propose(chosen).Select(p => new Row(p)).ToList();
        SortRows();
        scanned = true;
    });

    // Solo al revisar o al pulsar un título: si se ordenara siempre, las filas saltarían al cambiarles la carpeta.
    private void SortRows()
    {
        string Key(Row r) => sortColumn switch
        {
            0 => r.On ? "1" : "0",
            2 => ModPath.Folder(r.Proposal.Mod.Path),
            3 => r.Folder,
            _ => r.Proposal.Mod.Name,
        };
        int Group(Row r) => !config.UncertainFirst ? 0 : r.Proposal.Target is null ? 0 : !r.Proposal.Sure ? 1 : 2;

        var groups = rows.OrderBy(Group);
        var names = StringComparer.OrdinalIgnoreCase;
        rows = (sortDescending ? groups.ThenByDescending(Key, names) : groups.ThenBy(Key, names)).ThenBy(r => r.Proposal.Mod.Name, names).ToList();
    }

    // Lo que solo se sabe por los archivos: el aspecto (sculpts, tattoos...), los mods que Penumbra no reconoce, el tamaño
    // de los packs y el job.
    private void ReadFileTraits(List<ModEntry> chosen, Dictionary<string, ModTraits> traits, Dictionary<string, ModInfo> infos)
    {
        try
        {
            var names = chosen.ToDictionary(m => m.Directory, m => m.Name);
            foreach (var (directory, files) in library.ReadFiles(names.Keys.ToHashSet()))
            {
                var name = names[directory];
                var known = LookClassifier.Refine(traits.GetValueOrDefault(directory, ModTraits.Unknown), LookClassifier.Classify(files, name, infos.GetValueOrDefault(directory)));
                known = FileKinds.Refine(known, files, name, library.EmoteOf) with { Animations = LookClassifier.CountAnimations(files), AdultFile = AdultFinder.AdultFile(files) };
                if (known.Main is { } kind && SortRule.CanSplitByJob(kind)) known = known with { Jobs = JobFinder.Find(name, files, known.Actions, library.JobOf) };
                traits[directory] = known;
            }
        }
        catch (Exception e)
        {
            log.Warning(e, "Can't read which files the mods change, so some types of mods won't be recognized.");
        }
    }

    private Dictionary<string, ModInfo> ReadInfos()
    {
        try
        {
            return library.ReadInfos();
        }
        catch (Exception e)
        {
            log.Warning(e, "This Penumbra version is not fully supported: rules only look at names.");
            if (config.Rules!.Any(r => r.AdultOnly || r.FolderPerAuthor || r.FolderPerBody || r.Words.Count + r.Excluded.Count + r.Tags.Count + r.ExcludedTags.Count > 0))
                Say("With this version of Penumbra, rules can only look at the names of your mods, not at their authors, tags or options.", true);
            return [];
        }
    }

    // Salen de la lista los que ya se movieron; el resto conserva lo que eligió el jugador.
    private void RemoveMovedRows()
    {
        var now = mods.ToDictionary(m => m.Directory, m => ModPath.Folder(m.Path));
        rows.RemoveAll(r => r.On && now.GetValueOrDefault(r.Proposal.Mod.Directory) == r.Folder);
    }

    private void DrawRows(List<Row> visible, Vector2 size)
    {
        using var padding = ImRaii.PushStyle(ImGuiStyleVar.CellPadding, Theme.TableCellPadding);
        using var table = ImRaii.Table("##rows", 4, Theme.TableFlags | ImGuiTableFlags.Resizable, size);
        if (!table) return;
        ImGui.TableSetupColumn("##on", ImGuiTableColumnFlags.WidthFixed | ImGuiTableColumnFlags.NoResize, ImGui.GetFrameHeight());
        ImGui.TableSetupColumn("Mod", ImGuiTableColumnFlags.WidthStretch, 4);
        ImGui.TableSetupColumn("Now in", ImGuiTableColumnFlags.WidthStretch, 2);
        ImGui.TableSetupColumn("Move to", ImGuiTableColumnFlags.WidthStretch, 3);
        if (Theme.SortableHeaders(sortColumn, sortDescending, "##on", "Mod", "Now in", "Move to") is { } clicked)
        {
            sortDescending = clicked == sortColumn && !sortDescending;
            sortColumn = clicked;
            SortRows(); // se ve en el siguiente fotograma
        }

        // Solo se dibujan las filas que se ven: con miles de mods, dibujarlas todas bajaría los FPS.
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(visible.Count);
        while (clipper.Step())
            for (var i = clipper.DisplayStart; i < clipper.DisplayEnd; i++) DrawRow(visible[i]);
        clipper.End();
        clipper.Destroy();
    }

    private void DrawRow(Row row)
    {
        var mod = row.Proposal.Mod;
        using var id = ImRaii.PushId(mod.Directory);
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        var on = row.On;
        using (ImRaii.Disabled(row.Folder.Length == 0))
            if (ImGui.Checkbox("##on", ref on)) row.On = on;

        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        Colored(row.Proposal.Sure || NoRules ? Theme.Text : Theme.Warn, mod.Name);
        if (ImGui.IsItemHovered()) ImGui.SetTooltip($"{mod.Name}\n{row.Proposal.Reason}");

        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        Colored(Theme.TextSoft, FolderLabel(ModPath.Folder(mod.Path)));
        if (ImGui.IsItemHovered()) ImGui.SetTooltip(mod.Path);

        ImGui.TableNextColumn();
        ImGui.SetNextItemWidth(-1);
        var isNew = row.Folder.Length > 0 && !folders.Exists(row.Folder);
        using var combo = ImRaii.Combo("##folder", row.Folder.Length == 0 ? "Choose..." : isNew ? $"{row.Folder}  (new)" : row.Folder, ImGuiComboFlags.HeightLarge);
        if (combo) DrawFolderChoices(row);
    }

    // Buscar una carpeta existente o escribir una nueva.
    private void DrawFolderChoices(Row row)
    {
        if (ImGui.IsWindowAppearing())
        {
            folderSearch = "";
            ImGui.SetKeyboardFocusHere();
        }
        ImGui.SetNextItemWidth(Math.Max(220 * ImGuiHelpers.GlobalScale, ImGui.GetContentRegionAvail().X));
        Theme.Input("##folderSearch", "Search or type a new folder...", ref folderSearch, 200);

        var typed = ModPath.CleanFolder(folderSearch);
        if (typed.Length > 0 && !folders.Exists(typed) && ImGui.Selectable($"New folder: {typed}###new")) Choose(row, typed);
        // Lo propio de este mod, primero.
        if (typed.Length == 0 && (row.Proposal.Nsfw || row.Proposal.Choices.Count > 0))
        {
            if (row.Proposal.Nsfw && ImGui.Selectable("Not NSFW: sort it like a normal mod")) MarkNotNsfw(row);
            foreach (var choice in row.Proposal.Choices)
                if (ImGui.Selectable($"{choice}##choice", choice == row.Folder)) Choose(row, choice);
            ImGui.Separator();
        }
        foreach (var folder in folders.All)
            if (folder.Contains(typed, StringComparison.OrdinalIgnoreCase) && ImGui.Selectable(folder, folder == row.Folder))
                Choose(row, folder);
    }

    private static void Choose(Row row, string folder)
    {
        row.Folder = folder;
        row.On = row.Edited = true;
        ImGui.CloseCurrentPopup();
    }

    // Se recuerda para siempre (se puede olvidar en Settings) y solo se vuelve a calcular este mod.
    private void MarkNotNsfw(Row row) => Try("remember this mod", () =>
    {
        var mod = row.Proposal.Mod;
        config.NotNsfw.Add(mod.Directory);
        save();
        var at = rows.IndexOf(row);
        if (proposeAgain?.Invoke(mod) is { } proposal) rows[at] = new Row(proposal);
        else rows.RemoveAt(at);
        ImGui.CloseCurrentPopup();
    });

    private void AskSort()
    {
        // Los que cambian varios emotes o son de varios jobs: aquí se elige su subcarpeta, aunque no estén marcados.
        var several = rows.Where(r => r.Proposal.Choices.Count > 0 && !r.Edited).ToList();
        var before = several.Select(r => (r.Folder, r.On)).ToList();
        var useFirst = false;

        Ask(new Question("Move these mods?", "Move", () =>
        {
            // Cuentan todos los marcados, también los que el buscador esté ocultando.
            var chosen = rows.Where(r => r.On).ToList();
            if (chosen.Count == 0) Say("No mods were checked, so nothing was moved.");
            else StartMove(() => chosen.ToDictionary(r => r.Proposal.Mod.Directory, r => Sorter.PathIn(r.Folder, r.Proposal.Mod)), RemoveMovedRows, ReadLayout());
        }, [])
        {
            OfferSave = true,
            Width = several.Count > 0 ? 640 : 460,
            Details = () =>
            {
                DrawMoveSummary();
                if (several.Count == 0) return;
                Wrapped(Theme.Warn, $"{Count(several.Count)} with several emotes or jobs. Choose where each one goes:");
                if (ImGui.Checkbox("Use the first emote or job of each one", ref useFirst))
                    for (var i = 0; i < several.Count; i++)
                        (several[i].Folder, several[i].On) = useFirst ? (several[i].Proposal.Choices[0], true) : before[i];
                DrawSeveral(several);
            },
        });
    }

    private void DrawMoveSummary()
    {
        var chosen = rows.Where(r => r.On).ToList();
        Wrapped(Theme.Text, $"{Count(chosen.Count)} will change folder in Penumbra's list. You can undo it.");
        var unsure = chosen.Count(r => r is { Proposal: { Sure: false, Choices.Count: 0 }, Edited: false });
        if (unsure > 0) Wrapped(Theme.Warn, $"Uncertain: {Count(unsure)} (yellow in the list). Cancel if you want to check first.");

        var groups = chosen.GroupBy(r => r.Folder).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => $"{g.Key}{(folders.Exists(g.Key) ? "" : " (new)")}: {Count(g.Count())}").ToList();
        // Alto fijo: si cambiara al elegir, los botones se moverían bajo el ratón.
        using var list = ImRaii.Child("##groups", new Vector2(0, 8 * ImGui.GetTextLineHeightWithSpacing() + 2 * ImGui.GetStyle().WindowPadding.Y), true);
        if (!list) return;
        foreach (var line in groups) ImGui.TextUnformatted(line);
    }

    private static void DrawSeveral(List<Row> several)
    {
        const string Leave = "Don't move it";
        using var padding = ImRaii.PushStyle(ImGuiStyleVar.CellPadding, Theme.TableCellPadding);
        var rowHeight = ImGui.GetFrameHeight() + 2 * Theme.TableCellPadding.Y;
        using var table = ImRaii.Table("##several", 2, Theme.TableFlags, new Vector2(0, (Math.Min(several.Count, 6) + 1) * rowHeight));
        if (!table) return;
        ImGui.TableSetupColumn("Mod", ImGuiTableColumnFlags.WidthStretch, 1);
        ImGui.TableSetupColumn("Move to", ImGuiTableColumnFlags.WidthStretch, 1);
        Theme.TableHeaders("Mod", "Move to");
        foreach (var row in several)
        {
            using var id = ImRaii.PushId(row.Proposal.Mod.Directory);
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(row.Proposal.Mod.Name);
            if (ImGui.IsItemHovered()) ImGui.SetTooltip($"{row.Proposal.Mod.Name}\n{row.Proposal.Reason}");
            ImGui.TableNextColumn();
            ImGui.SetNextItemWidth(-1);
            using var combo = ImRaii.Combo("##choice", row.On ? row.Folder : Leave, ImGuiComboFlags.HeightLarge);
            if (!combo) continue;
            if (ImGui.Selectable(Leave, !row.On)) row.On = false;
            foreach (var folder in row.Proposal.Choices.Prepend(row.Proposal.Target!))
                if (ImGui.Selectable(folder, row.On && row.Folder == folder)) (row.Folder, row.On) = (folder, true);
        }
    }
}
