using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using UlaspModOrganizer.Library;
using UlaspModOrganizer.Sorting;
using UlaspModOrganizer.Templates;

namespace UlaspModOrganizer.Windows;

// Pestaña Folders: quitar carpetas y separadores de la lista de Penumbra. Los mods nunca se borran.
public sealed partial class MainWindow
{
    private FolderCount? folderCount; // null: esta versión de Penumbra no se puede limpiar
    private bool folderErrorLogged;

    private void CountFolders()
    {
        try
        {
            var tree = library.OpenFolders();
            folderCount = tree.Count();
            ReadLines(tree);
        }
        catch (Exception e)
        {
            folderCount = null;
            LogUnsupported(e);
        }
    }

    // Se comprueba cada pocos segundos: con un aviso en el registro basta.
    private void LogUnsupported(Exception e)
    {
        if (!folderErrorLogged) log.Warning(e, "This Penumbra version is not fully supported: folders and separators can't be changed.");
        folderErrorLogged = true;
    }

    private void DrawFolders()
    {
        Wrapped(Theme.TextSoft, "Clean up the folders of Penumbra's mod list. Your mods are never deleted, and neither are their files or settings.");
        if (folderCount is not { } count)
        {
            if (available) Wrapped(Theme.Warn, "Folders can't be removed with this version of Penumbra. You can still delete them in Penumbra.");
            return;
        }

        Theme.Heading("Empty folders");
        Wrapped(Theme.Text, $"{Folders(count.Empty)} without any mods. Useful after a sort or after changing template.");
        using (ImRaii.Disabled(count.Empty == 0))
            if (ImGui.Button("Remove empty folders"))
                Ask(new Question("Remove empty folders?", "Remove", RemoveEmptyFolders,
                [
                    (Theme.Text, $"{Folders(count.Empty)} without mods will be removed from Penumbra's list. No mod moves."),
                    (Theme.TextSoft, config.Undo is null ? "You can undo it." : "Undo will bring them back, but it will also undo your last change."),
                ]));

        Theme.Heading("Start from zero");
        Wrapped(Theme.Text, $"Takes every mod out of its folder and removes all folders ({count.Total}) and separators ({count.Separators}). "
            + "Then you can sort everything again without mixing it with the old folders.");
        using (ImRaii.Disabled(count.Total == 0 && count.Separators == 0))
            if (ImGui.Button("Remove all folders"))
                Ask(new Question("Remove all folders?", "Remove all folders", RemoveAllFolders,
                [
                    (Theme.Text, $"All {Count(mods.Count)} will be left loose in Penumbra's list, without folders. No mod is deleted."),
                    (Theme.Text, $"{Folders(count.Total)} and {count.Separators} separator(s) will be removed."),
                    (Theme.TextSoft, "Undo, or a saved template, brings back your folders, colors and separators."),
                ]) { OfferSave = true });

        DrawSeparators();
    }

    private static string Folders(int number) => number == 1 ? "1 folder" : $"{number} folders";

    private void RemoveEmptyFolders() => Try("remove the empty folders", () =>
    {
        var tree = library.OpenFolders();
        // Se suma al Undo que ya haya: así, después de un sort, se puede deshacer todo junto.
        config.Undo ??= OrderTemplate.Capture("", [], null, DateTime.UtcNow);
        config.Undo.Layout ??= tree.ReadLayout();
        save();
        var removed = tree.RemoveEmpty(separators: false);
        RefreshMods();
        Say($"{Folders(removed)} removed.");
    });

    private void RemoveAllFolders() => Try("remove the folders", () =>
    {
        // Lo primero es leer cómo está: si esta versión no lo permite, salta el error y no se ha movido ningún mod.
        var before = library.OpenFolders().ReadLayout();
        StartMove(() => library.ReadMods().ToDictionary(m => m.Directory, m => Sorter.PathIn("", m)), () =>
        {
            library.OpenFolders().RemoveEmpty(separators: true);
            config.Source = AllMods;
            save();
            scanned = false;
            RefreshMods();
            if (folderCount is { Total: 0 }) Say("All folders removed. Go to Sort and press Scan to sort your mods again.");
            else Say("Some folders still have mods that could not be moved, so they were kept. See /xllog for details.", true);
        }, before);
    });
}
