using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using UlaspModOrganizer.Sorting;

namespace UlaspModOrganizer.Windows;

// Presets de la pestaña Rules: las reglas son siempre las de un preset. Elegir otro cambia las reglas en uso, y Save changes guarda en él.
public sealed partial class MainWindow
{
    private string presetName = "";
    private RulePreset? renamingPreset; // null: se está creando uno
    private bool openPresetName;

    // null: el que viene con el plugin.
    private RulePreset? OwnPreset => config.RulePresets.Find(p => p.Name == config.ActivePreset);

    private void DrawPresetBar()
    {
        var own = OwnPreset;
        var name = own?.Name ?? config.ActivePreset ?? ActivePreset.None;
        var gap = ImGui.GetStyle().ItemSpacing.X;

        ImGui.AlignTextToFramePadding();
        Colored(Theme.TextSoft, "Preset");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(Math.Min(260 * ImGuiHelpers.GlobalScale, ImGui.GetContentRegionAvail().X - 5 * (IconWidth + gap)));
        using (var combo = ImRaii.Combo("##presets", RulesChanged ? $"{name} *" : name))
            if (combo)
                foreach (var other in ActivePreset.BuiltIn.Concat(config.RulePresets.Select(p => p.Name)).ToList())
                    if (ImGui.Selectable(other, other == name) && other != name) AskSwitch(other);
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("A preset is a set of rules. The one you choose here is the one in use.");

        ImGui.SameLine();
        if (IconButton(FontAwesomeIcon.Plus, "new", "New preset", "Saves the rules below as another preset and starts using it.")) AskPresetName(null);
        ImGui.SameLine();
        if (IconButton(FontAwesomeIcon.Pen, "rename", "Rename", own is null ? "This one comes with the plugin and can't be renamed." : "Changes the name of this preset.", own is not null)) AskPresetName(own);
        ImGui.SameLine();
        if (IconButton(FontAwesomeIcon.Copy, "copy", "Copy to share", draft.Count == 0 ? "There are no rules to copy." : "Copies the rules below as a code, so others can import them.\nIt has nothing about your mods.", draft.Count > 0))
            Try("copy the preset", () =>
            {
                ImGui.SetClipboardText(RuleCode.Encode(new RulePreset { Name = name, Rules = draft }));
                Say($"\"{name}\" copied. Paste it in a chat to share it.");
            });
        ImGui.SameLine();
        if (IconButton(FontAwesomeIcon.FileImport, "import", "Import", "Adds a preset from a code you have copied.")) Import();
        ImGui.SameLine();
        if (IconButton(FontAwesomeIcon.Trash, "delete", "Delete preset", own is null ? "This one comes with the plugin and can't be deleted." : $"Deletes \"{name}\" with all its rules.", own is not null))
            Ask(new Question("Delete this preset?", "Delete", () => Try("delete the preset", () =>
            {
                config.RulePresets.Remove(own!);
                UsePreset(ActivePreset.None);
                Say($"Preset \"{name}\" deleted. There are no rules in use now.");
            }),
            [
                (Theme.Lilac, name),
                (Theme.Text, "All its rules are deleted, and no rules will be in use until you choose another preset. No mod moves."),
                (Theme.Warn, "This can't be undone."),
            ]));
        DrawPresetName();
    }

    // Lo que no se ha guardado se pierde al cambiar: solo entonces hace falta preguntar.
    private void AskSwitch(string name)
    {
        void Switch() => Try("change the preset", () =>
        {
            UsePreset(name);
            var off = !config.NsfwRules && draft.Any(r => r.AdultOnly);
            Say($"Now using \"{name}\".{(off ? " Its NSFW rules do nothing until you turn them on in Settings." : "")}");
        });

        if (!RulesChanged) Switch();
        else Ask(new Question("Change the preset?", "Change without saving", Switch,
        [
            (Theme.Lilac, name),
            (Theme.Warn, "You have unsaved changes in the current rules, and they will be lost. Cancel and press Save changes to keep them."),
        ]));
    }

    private void UsePreset(string name)
    {
        config.ActivePreset = name;
        config.Rules = (OwnPreset?.Rules ?? ActivePreset.BuiltInRules(name) ?? []).Select(r => r.Clone()).ToList();
        save();
        ResetRuleDraft();
        rescan = scanned; // la lista de Sort se vuelve a calcular con las reglas nuevas
    }

    private void SaveRules()
    {
        // Los que vienen con el plugin no cambian: los cambios van a uno nuevo.
        if (OwnPreset is not { } own)
        {
            AskPresetName(null);
            return;
        }
        Try("save the rules", () =>
        {
            own.Rules = draft.Select(r => r.Clone()).ToList();
            config.Words = [.. KnownWords(false)];
            config.Tags = [.. KnownWords(true)];
            UsePreset(own.Name);
            Say($"Changes saved in \"{own.Name}\".");
        });
    }

    private void AskPresetName(RulePreset? rename)
    {
        renamingPreset = rename;
        presetName = rename?.Name ?? ActivePreset.FreeName("My rules", config.RulePresets);
        openPresetName = true;
    }

    private void DrawPresetName()
    {
        if (openPresetName) ImGui.OpenPopup("##presetName");
        openPresetName = false;
        using var popup = ImRaii.Popup("##presetName");
        if (!popup) return;
        Colored(Theme.TextSoft, renamingPreset is null ? "Save these rules as a new preset" : "Rename this preset");
        if (ImGui.IsWindowAppearing()) ImGui.SetKeyboardFocusHere();
        ImGui.SetNextItemWidth(260 * ImGuiHelpers.GlobalScale);
        var enter = Theme.Input("##name", "Name...", ref presetName, 60, ImGuiInputTextFlags.EnterReturnsTrue);

        var name = presetName.Trim();
        var same = renamingPreset is not null && name.Equals(renamingPreset.Name, StringComparison.OrdinalIgnoreCase);
        var free = same || ActivePreset.NameIsFree(name, config.RulePresets);
        if (!free) Colored(Theme.Warn, "There is already a preset with that name.");
        var valid = name.Length > 0 && free;
        using (ImRaii.Disabled(!valid))
            if ((Theme.PrimaryButton(renamingPreset is null ? "Save preset" : "Rename") || enter) && valid)
            {
                ImGui.CloseCurrentPopup();
                if (renamingPreset is { } old) RenamePreset(old, name);
                else SaveNewPreset(name);
            }
    }

    // Los cambios sin guardar siguen como estaban.
    private void RenamePreset(RulePreset preset, string name) => Try("rename the preset", () =>
    {
        if (config.ActivePreset == preset.Name) config.ActivePreset = name;
        preset.Name = name;
        save();
        Say($"Renamed to \"{name}\".");
    });

    private void SaveNewPreset(string name) => Try("save the preset", () =>
    {
        config.RulePresets.Add(new RulePreset { Name = name, Rules = draft.Select(r => r.Clone()).ToList() });
        config.Words = [.. KnownWords(false)];
        config.Tags = [.. KnownWords(true)];
        UsePreset(name);
        Say($"Preset \"{name}\" saved and in use.");
    });

    private static float IconWidth => ImGui.GetFrameHeight() * 1.2f;

    // Botón pequeño con solo un icono. Su nombre y qué hace salen al pasar el ratón, también si está apagado.
    private static bool IconButton(FontAwesomeIcon icon, string id, string name, string help = "", bool enabled = true)
    {
        var height = ImGui.GetFrameHeight();
        bool clicked;
        using (ImRaii.Disabled(!enabled))
        using (ImRaii.PushFont(UiBuilder.IconFont))
        using (ImRaii.PushStyle(ImGuiStyleVar.FramePadding, Vector2.Zero))
            clicked = ImGui.Button($"{icon.ToIconString()}##{id}", new Vector2(height * 1.2f, height));
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) ImGui.SetTooltip(help.Length == 0 ? name : $"{name}\n{help}");
        return clicked;
    }

    private void Import()
    {
        if (RuleCode.Decode(ImGui.GetClipboardText()) is not { } preset)
        {
            Say("There is no valid preset in your clipboard. Copy the whole code and try again.", true);
            return;
        }
        preset.Name = ActivePreset.FreeName(preset.Name, config.RulePresets);
        // Con las reglas NSFW apagadas, es el jugador quien decide si las enciende.
        var nsfw = !config.NsfwRules && preset.Rules.Any(r => r.AdultOnly);
        void Add(bool enable) => Try("add the preset", () =>
        {
            config.RulePresets.Add(preset);
            if (enable) config.NsfwRules = true;
            save();
            if (enable) RulesWereChanged();
            Say($"Preset \"{preset.Name}\" added{(enable ? " and NSFW rules enabled" : "")}. Choose it in the list to use it.");
        });

        (Vector4, string)[] warning = nsfw
            ? [(Theme.Warn, "This preset includes NSFW rules, and you have them turned off. Do you want to enable NSFW rules? If not, the rest of the preset still works. You can change this in Settings at any time.")]
            : [];
        Ask(new Question("Add this preset?", nsfw ? "Add and enable NSFW" : "Add preset", () => Add(nsfw),
        [
            (Theme.Lilac, preset.Name),
            (Theme.Text, "It is added to your list. The rules you are using now don't change."),
            .. warning,
        ])
        {
            Details = () => DrawRuleSummary(preset),
            Other = nsfw ? ("Add, keep NSFW off", () => Add(false)) : null,
        });
    }

    // Qué trae un preset, para verlo antes de aceptarlo.
    private static void DrawRuleSummary(RulePreset preset)
    {
        var height = Math.Min(preset.Rules.Count, 10) * ImGui.GetTextLineHeightWithSpacing() + 16 * ImGuiHelpers.GlobalScale;
        using var list = ImRaii.Child("##summary", new Vector2(0, height), true);
        if (!list) return;
        foreach (var rule in preset.Rules)
        {
            var what = rule.Kind == ModKind.Any ? "Any type" : Sorter.Label(rule.Kind);
            if (rule.AdultOnly) what += ", NSFW";
            if (rule.Words.Count > 0) what += $"{(rule.WordsAdd ? ", plus" : ", with")} {string.Join(" or ", rule.Words)}";
            if (rule.Tags.Count > 0) what += $"{(rule.TagsAdd ? ", plus" : ", with")} tag {string.Join(" or ", rule.Tags)}";
            if (rule.Excluded.Count > 0) what += $", without {string.Join(" or ", rule.Excluded)}";
            if (rule.ExcludedTags.Count > 0) what += $", without tag {string.Join(" or ", rule.ExcludedTags)}";
            ImGui.TextUnformatted($"{what}: {rule.Folder}");
        }
    }
}
