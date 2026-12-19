using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using UlaspModOrganizer.Library;
using UlaspModOrganizer.Sorting;

namespace UlaspModOrganizer.Windows;

// Sección Separators de la pestaña Folders: las carpetas en su orden, para poner líneas entre ellas.
public sealed partial class MainWindow
{
    private List<FolderLine> lines = [];
    private string linesFolder = ""; // qué carpeta se está editando; "" = la lista principal
    private Vector4 lineColor = ThemePresets.Default.Accent;

    private static string LinesLabel(string folder) => folder.Length == 0 ? "Main list" : $"Inside {folder}";

    private void ReadLines(FolderTree tree)
    {
        if (tree.ReadLines(linesFolder) is not { } read)
        {
            linesFolder = "";
            read = tree.ReadLines("") ?? [];
        }
        lines = read;
    }

    private void DrawSeparators()
    {
        Theme.Heading("Separators");
        Wrapped(Theme.TextSoft, "Press + to add a line above a folder. Changes are applied to Penumbra right away. "
            + "Lines follow the folder above them, and their place is right when Penumbra sorts folders from A to Z.");

        ImGui.SetNextItemWidth(240 * ImGuiHelpers.GlobalScale);
        using (var combo = ImRaii.Combo("##linesFolder", LinesLabel(linesFolder), ImGuiComboFlags.HeightLarge))
            if (combo)
                foreach (var folder in folders.All.Select(ModPath.Folder).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase))
                    if (ImGui.Selectable(LinesLabel(folder), folder == linesFolder)) ShowLines(folder);
        ImGui.SameLine();
        // El color solo está en memoria hasta que se pone una línea o se pulsa Color.
        ImGui.ColorEdit4("Color for new lines", ref lineColor, ImGuiColorEditFlags.NoInputs);

        var height = Math.Max(200 * ImGuiHelpers.GlobalScale, ImGui.GetContentRegionAvail().Y);
        using var list = ImRaii.Child("##lines", new Vector2(0, height), true);
        if (list) DrawLines();
    }

    private void ShowLines(string folder)
    {
        linesFolder = folder;
        Try("read the folders", () => ReadLines(library.OpenFolders()));
    }

    private void DrawLines()
    {
        // Lo que se pulse se hace al final: cambiar la lista mientras se dibuja confundiría a ImGui.
        Action<FolderTree>? action = null;
        var ordered = lines.Where(l => !l.AmongMods).ToList();
        var names = ordered.Where(l => !l.IsSeparator).Select(l => ModPath.Leaf(l.Path)).ToList();
        var color = ImGui.ColorConvertFloat4ToU32(lineColor);
        var above = 0; // cuántas carpetas van ya dibujadas: es el hueco en el que estamos

        string? FolderBefore(int gap) => gap == 0 ? null : names[gap - 1];

        foreach (var line in ordered)
        {
            using var id = ImRaii.PushId(line.Path);
            var gap = above;
            if (line.IsSeparator)
            {
                if (DrawLineButtons(gap > 0, gap < names.Count, out var target, gap)) action = tree => Place(tree, line, FolderBefore(target), line.Color ?? color);
                ImGui.SameLine();
                if (ImGui.Button("Color")) action = tree => Place(tree, line, FolderBefore(gap), color);
                if (ImGui.IsItemHovered()) ImGui.SetTooltip("Paints this line with the color chosen above.");
                ImGui.SameLine();
                if (IconButton(Dalamud.Interface.FontAwesomeIcon.Trash, "remove", "Remove this line")) action = tree => tree.RemoveSeparator(line.Path);
                ImGui.SameLine();
                DrawColorLine(line.Color);
                continue;
            }

            if (ImGui.Button("+", new Vector2(ImGui.GetFrameHeight()))) action = tree => tree.AddSeparator(linesFolder, FolderBefore(gap), color);
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Add a line above this folder.");
            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(ModPath.Leaf(line.Path));
            above++;
        }

        if (names.Count == 0) Colored(Theme.TextSoft, "There are no folders here.");
        else if (ImGui.Button("Add a line at the end")) action = tree => tree.AddSeparator(linesFolder, names[^1], color);

        // Los que Penumbra pone entre los mods sueltos van por fecha: aquí solo se pueden quitar o pasar a las carpetas.
        foreach (var line in lines.Where(l => l.AmongMods))
        {
            using var id = ImRaii.PushId(line.Path);
            ImGui.Spacing();
            Wrapped(Theme.TextSoft, "You also have a line between the mods that are not in any folder. Penumbra places it by date, so it can't be moved from here.");
            if (ImGui.Button("Use it between folders")) action = tree => Place(tree, line, null, line.Color ?? color);
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Takes it to the top of this list. Then you can place it with the arrows.");
            ImGui.SameLine();
            if (ImGui.Button("Remove line")) action = tree => tree.RemoveSeparator(line.Path);
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Deletes only the line. Your mods stay where they are.");
        }

        if (action is null) return;
        Try("change the separators", () =>
        {
            action(library.OpenFolders());
            RefreshMods();
        });
    }

    private static bool DrawLineButtons(bool canGoUp, bool canGoDown, out int target, int gap)
    {
        target = gap;
        using (ImRaii.Disabled(!canGoUp))
            if (ImGui.ArrowButton("##up", ImGuiDir.Up)) target = gap - 1;
        ImGui.SameLine();
        using (ImRaii.Disabled(!canGoDown))
            if (ImGui.ArrowButton("##down", ImGuiDir.Down)) target = gap + 1;
        return target != gap;
    }

    // Mover o pintar una línea es poner otra y quitar la vieja, en ese orden: si algo falla, no se pierde.
    private void Place(FolderTree tree, FolderLine line, string? after, uint color)
    {
        tree.AddSeparator(linesFolder, after, color);
        tree.RemoveSeparator(line.Path);
    }

    private static void DrawColorLine(uint? color)
    {
        var start = ImGui.GetCursorScreenPos();
        var size = new Vector2(Math.Max(1, ImGui.GetContentRegionAvail().X), ImGui.GetFrameHeight());
        var y = start.Y + size.Y / 2;
        ImGui.GetWindowDrawList().AddLine(start with { Y = y }, new Vector2(start.X + size.X, y), color ?? ImGui.GetColorU32(Theme.TextSoft), 2 * ImGuiHelpers.GlobalScale);
        ImGui.Dummy(size);
    }
}
