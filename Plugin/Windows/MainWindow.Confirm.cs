using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace UlaspModOrganizer.Windows;

// La ventana de confirmación de todo lo que cambia o pierde algo. Solo hay una a la vez.
public sealed partial class MainWindow
{
    // Details: dibuja algo más encima del texto. OfferSave: ofrece guardar el orden actual si no está en un template.
    private sealed record Question(string Title, string Button, Action Yes, (Vector4 Color, string Text)[] Lines)
    {
        public Action? Details { get; init; }
        public (string Button, Action Yes)? Other { get; init; } // otra forma de decir que sí
        public bool OfferSave { get; init; }
        public float Width { get; init; } = 460;
    }

    private Question? question;
    private bool openQuestion;

    private void Ask(Question asked)
    {
        question = asked;
        openQuestion = true;
    }

    // Se llama fuera de las pestañas: ImGui exige abrir y dibujar la ventana emergente en el mismo nivel.
    private void DrawQuestion()
    {
        if (question is not { } asked) return;
        var label = $"{asked.Title}###question";
        if (openQuestion) ImGui.OpenPopup(label);
        openQuestion = false;

        ImGui.SetNextWindowSize(new Vector2(asked.Width, 0) * ImGuiHelpers.GlobalScale);
        using var popup = ImRaii.PopupModal(label, ImGuiWindowFlags.NoResize);
        if (!popup) return;

        asked.Details?.Invoke();
        foreach (var (color, text) in asked.Lines) Wrapped(color, text);
        if (asked.OfferSave && !CurrentOrderIsSaved)
        {
            Wrapped(Theme.Warn, "Your current order is not saved in any template. Save it first if you may want to come back to it later.");
            if (ImGui.Button("Save current order")) SaveTemplate(FreeName("My order"));
        }
        ImGui.Separator();

        if (Theme.PrimaryButton(asked.Button))
        {
            ImGui.CloseCurrentPopup();
            asked.Yes();
        }
        ImGui.SameLine();
        if (asked.Other is { } other)
        {
            if (ImGui.Button(other.Button))
            {
                ImGui.CloseCurrentPopup();
                other.Yes();
            }
            ImGui.SameLine();
        }
        if (ImGui.Button("Cancel")) ImGui.CloseCurrentPopup();
    }
}
