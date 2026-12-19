using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;

namespace UlaspModOrganizer.Windows;

// Ajustes: reglas NSFW y tema de colores, en una ventana angosta para que quepa en pantallas pequeñas.
public sealed class SettingsWindow : Window
{
    private readonly Configuration configuration;
    private readonly Action save;
    private readonly Action nsfwChanged;
    private (int Colors, int Vars) themePushed;

    public SettingsWindow(Configuration configuration, Action save, Action nsfwChanged) : base("Settings###UlaspModOrganizerThemes")
    {
        this.configuration = configuration;
        this.save = save;
        this.nsfwChanged = nsfwChanged;
        Size = new Vector2(270, 440);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(230, 160), MaximumSize = new Vector2(500, 600) };
    }

    public override void PreDraw() => themePushed = Theme.Push();
    public override void PostDraw() => Theme.Pop(themePushed);

    public override void Draw()
    {
        Theme.Heading("Rules");
        var nsfw = configuration.NsfwRules;
        if (ImGui.Checkbox("Enable NSFW rules", ref nsfw))
        {
            configuration.NsfwRules = nsfw;
            save();
            nsfwChanged();
        }
        ImGui.PushStyleColor(ImGuiCol.Text, Theme.TextSoft);
        ImGui.TextWrapped("Adds rules to keep adult mods in their own folder.");
        ImGui.PopStyleColor();
        if (configuration.NotNsfw.Count > 0)
        {
            ImGui.TextWrapped($"Mods marked as not NSFW: {configuration.NotNsfw.Count}");
            if (ImGui.Button("Forget them"))
            {
                configuration.NotNsfw.Clear();
                save();
                nsfwChanged();
            }
        }

        Theme.Heading("Color theme");
        foreach (var palette in ThemePresets.All)
        {
            if (!ThemeRow(palette) || Theme.Current == palette) continue;
            Theme.Current = palette;
            configuration.ThemeName = palette.Name;
            save();
        }
    }

    // Una fila por tema, con sus propios colores: nombre a la izquierda y muestras a la derecha.
    private static bool ThemeRow(ThemePalette palette)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var size = new Vector2(Math.Max(1, ImGui.GetContentRegionAvail().X), 28 * scale);
        var min = ImGui.GetCursorScreenPos();
        var max = min + size;
        var clicked = ImGui.InvisibleButton($"##theme{palette.Name}", size);
        var selected = Theme.Current == palette;
        var draw = ImGui.GetWindowDrawList();

        draw.AddRectFilled(min, max, ImGui.GetColorU32(ImGui.IsItemHovered() ? palette.PanelHover : palette.Background), 5 * scale);
        draw.AddRect(min, max, ImGui.GetColorU32(selected ? palette.Accent : palette.Border), 5 * scale, ImDrawFlags.None, (selected ? 2.5f : 1f) * scale);
        draw.AddText(new Vector2(min.X + 10 * scale, min.Y + (size.Y - ImGui.GetTextLineHeight()) / 2), ImGui.GetColorU32(palette.Text), palette.Name);

        var dot = 12 * scale;
        var x = max.X - 3 * (dot + 5 * scale) - 5 * scale;
        var y = min.Y + (size.Y - dot) / 2;
        foreach (var color in new[] { palette.Accent, palette.AccentLight, palette.PanelActive })
        {
            draw.AddRectFilled(new Vector2(x, y), new Vector2(x + dot, y + dot), ImGui.GetColorU32(color), 3 * scale);
            x += dot + 5 * scale;
        }
        return clicked;
    }
}
