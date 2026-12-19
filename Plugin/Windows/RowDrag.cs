using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using UlaspModOrganizer.Sorting;

namespace UlaspModOrganizer.Windows;

// Arrastrar filas con un asa para cambiar su orden. En cada fotograma: Begin, Handle en cada fila y End después de la última.
public sealed class RowDrag
{
    private readonly List<float> tops = [];
    private int? from;

    public void Begin() => tops.Clear();

    public bool IsDragging(int row) => from == row;

    // Va al principio de la fila.
    public void Handle(int row)
    {
        tops.Add(ImGui.GetCursorScreenPos().Y);
        var size = ImGui.GetFrameHeight();
        using (ImRaii.PushFont(UiBuilder.IconFont))
        using (ImRaii.PushStyle(ImGuiStyleVar.FramePadding, Vector2.Zero))
            ImGui.Button($"{FontAwesomeIcon.GripVertical.ToIconString()}##drag", new Vector2(size, size));
        if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left)) from = row;
        if (from is null && ImGui.IsItemHovered()) ImGui.SetTooltip("Hold and drag to move it.");
    }

    // Dibuja dónde caería la fila. Devuelve el cambio al soltarla. Llamar dentro de la tabla o lista que se desplaza.
    public (int From, int To)? End(Func<int, string> label)
    {
        if (from is not { } row) return null;
        var released = ImGui.IsMouseReleased(ImGuiMouseButton.Left);
        if (row >= tops.Count || (!released && !ImGui.IsMouseDown(ImGuiMouseButton.Left)))
        {
            from = null; // se soltó mientras la ventana no se dibujaba
            return null;
        }

        var height = ImGui.GetFrameHeight();
        var mouse = ImGui.GetMousePos().Y;
        var gap = ListOrder.Gap(tops, height, mouse);
        var to = ListOrder.Target(row, gap);
        if (released)
        {
            from = null;
            return to == row ? null : (row, to);
        }

        // Cerca de un borde, la lista se desplaza sola.
        var min = ImGui.GetWindowPos();
        var max = min + ImGui.GetWindowSize();
        var speed = 500 * ImGui.GetIO().DeltaTime;
        if (mouse < min.Y + 2 * height) ImGui.SetScrollY(Math.Max(0, ImGui.GetScrollY() - speed));
        else if (mouse > max.Y - height) ImGui.SetScrollY(Math.Min(ImGui.GetScrollMaxY(), ImGui.GetScrollY() + speed));

        var space = tops.Count > 1 ? tops[1] - tops[0] - height : 0;
        var line = Math.Clamp((gap < tops.Count ? tops[gap] : tops[^1] + height + space) - space / 2, min.Y, max.Y);
        ImGui.GetForegroundDrawList(ImGui.GetWindowViewport()).AddLine(new Vector2(min.X, line), new Vector2(max.X, line), ImGui.GetColorU32(Theme.Violet), 3);
        ImGui.SetTooltip(label(row));
        return null;
    }
}
