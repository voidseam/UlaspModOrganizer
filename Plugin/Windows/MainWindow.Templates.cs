using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using UlaspModOrganizer.Templates;

namespace UlaspModOrganizer.Windows;

// Pestaña Templates: guardar el orden actual y cambiar entre los guardados.
public sealed partial class MainWindow
{
    private Dictionary<OrderTemplate, TemplateDiff> diffs = [];
    private string newTemplate = "";
    private (OrderTemplate Template, string Text)? renaming; // solo en memoria hasta pulsar Save

    private void CompareTemplates() => diffs = config.Templates.ToDictionary(t => t, t => t.Compare(mods, layout));

    private bool NameIsFree(string name, OrderTemplate? except = null) =>
        !config.Templates.Any(t => t != except && t.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    // ¿Se podría volver justo al orden actual con alguno de los guardados?
    private bool CurrentOrderIsSaved => diffs.Values.Any(d => d.InUse && d.Added == 0);

    private string FreeName(string name)
    {
        var free = name;
        for (var i = 2; !NameIsFree(free); i++) free = $"{name} ({i})";
        return free;
    }

    private void SaveTemplate(string name) => Try("save the template", () =>
    {
        RefreshMods();
        config.Templates.Add(OrderTemplate.Capture(name, mods, layout, DateTime.UtcNow));
        save();
        CompareTemplates();
        Say($"Template \"{name}\" saved with {Contents(config.Templates[^1])}.");
    });

    private static string Contents(OrderTemplate template) => template.Layout is { } saved
        ? $"{Count(template.Paths.Count)}, {Folders(saved.Folders.Count)} and {saved.Separators.Count} separator(s)"
        : $"{Count(template.Paths.Count)} (without folder colors and separators)";

    private void DrawTemplates()
    {
        Wrapped(Theme.TextSoft, "A template remembers the folder of every mod, the folder colors and the separators, exactly as they are now. Save as many as you want and switch between them.");

        var name = newTemplate.Trim();
        var free = NameIsFree(name);
        ImGui.SetNextItemWidth(Math.Max(120, ImGui.GetContentRegionAvail().X - ButtonWidth("Save current order") - ImGui.GetStyle().ItemSpacing.X));
        var enter = Theme.Input("##newTemplate", "Name for the current order...", ref newTemplate, 60, ImGuiInputTextFlags.EnterReturnsTrue);
        ImGui.SameLine();
        var canSave = available && name.Length > 0 && free;
        using (ImRaii.Disabled(!canSave))
            if ((Theme.PrimaryButton("Save current order") || enter) && canSave)
            {
                SaveTemplate(name);
                newTemplate = "";
            }
        if (!free) Wrapped(Theme.Warn, "There is already a template with that name. Use its Update button to replace it.");

        using (var list = ImRaii.Child("##templateList", Vector2.Zero, true))
            if (list)
            {
                if (config.Templates.Count == 0) Colored(Theme.TextSoft, "Nothing here yet.");
                for (var i = 0; i < config.Templates.Count; i++)
                {
                    using var id = ImRaii.PushId(i);
                    DrawTemplate(config.Templates[i]);
                    ImGui.Separator();
                }
            }
    }

    private void DrawTemplate(OrderTemplate template)
    {
        var diff = diffs.GetValueOrDefault(template);
        if (renaming is { } edit && edit.Template == template) DrawRename(template, edit.Text);
        else Colored(Theme.Lilac, template.Name);

        if (diff is not null && available)
        {
            ImGui.SameLine();
            Colored(diff.InUse ? Theme.Good : Theme.TextSoft, diff.InUse ? "In use"
                : diff.Wanted.Count > 0 ? $"{Count(diff.Wanted.Count)} in a different place" : "Different folders, colors or separators");
        }
        Colored(Theme.TextSoft, $"Saved {template.SavedAt.ToLocalTime():g}: {Contents(template)}");

        using (ImRaii.Disabled(!available || diff is null || diff.InUse))
            if (ImGui.Button("Use") && diff is not null) AskUse(template, diff);
        ImGui.SameLine();
        using (ImRaii.Disabled(!available))
            if (ImGui.Button("Update"))
                Ask(new Question("Update this template?", "Update", () => UpdateTemplate(template),
                [
                    (Theme.Lilac, template.Name),
                    (Theme.Text, "It will be replaced with the current order of your mods, folders and separators."),
                    (Theme.Warn, "The order it has now will be lost. This can't be undone."),
                ]));
        ImGui.SameLine();
        if (ImGui.Button("Rename")) renaming = (template, template.Name);
        ImGui.SameLine();
        if (ImGui.Button("Delete"))
            Ask(new Question("Delete this template?", "Delete", () => DeleteTemplate(template),
            [
                (Theme.Lilac, template.Name),
                (Theme.Text, "Your mods stay where they are."),
                (Theme.Warn, "This can't be undone."),
            ]));
    }

    private void UpdateTemplate(OrderTemplate template) => Try("update the template", () =>
    {
        RefreshMods();
        template.Update(mods, layout, DateTime.UtcNow);
        save();
        CompareTemplates();
        Say($"Template \"{template.Name}\" now has the current order.");
    });

    private void DeleteTemplate(OrderTemplate template) => Try("delete the template", () =>
    {
        config.Templates.Remove(template);
        diffs.Remove(template);
        save();
        Say($"Template \"{template.Name}\" deleted.");
    });

    private void DrawRename(OrderTemplate template, string text)
    {
        ImGui.SetNextItemWidth(240 * ImGuiHelpers.GlobalScale);
        var enter = Theme.Input("##rename", null, ref text, 60, ImGuiInputTextFlags.EnterReturnsTrue);
        renaming = (template, text);
        var name = text.Trim();
        var valid = name.Length > 0 && NameIsFree(name, template);
        ImGui.SameLine();
        using (ImRaii.Disabled(!valid))
            if ((ImGui.Button("Save") || enter) && valid)
            {
                renaming = null;
                Try("rename the template", () =>
                {
                    template.Name = name;
                    save();
                });
            }
        ImGui.SameLine();
        if (ImGui.Button("Cancel")) renaming = null;
    }

    private void AskUse(OrderTemplate template, TemplateDiff diff)
    {
        var lines = new List<(Vector4, string)>
        {
            (Theme.Lilac, template.Name),
            (Theme.Text, $"{Count(diff.Wanted.Count)} will go back to the folder saved in this template. {Count(diff.InPlace)} already in place."),
        };
        if (diff.Added > 0) lines.Add((Theme.Warn, $"{Count(diff.Added)} installed after saving it will stay where they are."));
        if (diff.Missing > 0) lines.Add((Theme.Warn, $"{Count(diff.Missing)} of this template no longer installed, so ignored."));
        lines.Add((Theme.Text, template.Layout is null
            ? "This template has no folder colors or separators, so they stay as they are."
            : "Folder colors and separators will also be like in the template. Empty folders that are not in it will be removed."));
        lines.Add((Theme.TextSoft, "You can undo it."));
        Ask(new Question("Use this template?", "Use template", () => Restore(template), lines.ToArray())
            { OfferSave = true });
    }
}
