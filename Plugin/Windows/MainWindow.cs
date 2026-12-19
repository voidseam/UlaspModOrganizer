using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using UlaspModOrganizer.Library;
using UlaspModOrganizer.Sorting;
using UlaspModOrganizer.Templates;

namespace UlaspModOrganizer.Windows;

// Ventana principal: ordenar, templates y reglas. Cada pestaña está en su propio archivo.
public sealed partial class MainWindow : Window
{
    private readonly IModLibrary library;
    private readonly Mover mover;
    private readonly Configuration config;
    private readonly Action save;
    private readonly IPluginLog log;
    private readonly Action openSettings;

    private List<ModEntry> mods = [];
    private FolderBook folders = new([]);
    private ListLayout? layout; // el aspecto actual de la lista; null si esta versión de Penumbra no deja leerlo
    private bool available;
    private DateTime nextCheck;
    private Action? afterMove;
    private string message = "";
    private bool messageIsError;
    private (int Colors, int Vars) themePushed;

    public MainWindow(IModLibrary library, Mover mover, Configuration config, Action save, IPluginLog log, Action openSettings)
        : base("UMO - Ulasp's Mod Organizer###UlaspModOrganizerMain")
    {
        this.library = library;
        this.mover = mover;
        this.config = config;
        this.save = save;
        this.log = log;
        this.openSettings = openSettings;
        ResetRuleDraft();
        mover.Finished += OnMoveFinished;
        Size = new Vector2(860, 600);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(560, 360), MaximumSize = new Vector2(1900, 1400) };
    }

    public override void PreDraw() => themePushed = Theme.Push();
    public override void PostDraw() => Theme.Pop(themePushed);

    public override void OnOpen()
    {
        message = "";
        nextCheck = default;
    }

    public override void Draw()
    {
        using var spacing = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, new Vector2(8, 6) * ImGuiHelpers.GlobalScale);
        using var padding = ImRaii.PushStyle(ImGuiStyleVar.FramePadding, new Vector2(8, 5) * ImGuiHelpers.GlobalScale);

        // Cada pocos segundos basta para enterarse de mods instalados o movidos en Penumbra con la ventana abierta.
        if (!mover.Running && DateTime.UtcNow >= nextCheck) RefreshMods();

        DrawHeader();
        DrawTabs();
        DrawQuestion();
    }

    private void DrawTabs()
    {
        // Mientras se mueven mods no se puede cambiar nada más.
        using var busy = ImRaii.Disabled(mover.Running);
        using var tabs = ImRaii.TabBar("##tabs");
        if (!tabs) return;
        DrawTab("Sort###sort", DrawSort);
        DrawTab($"Templates ({config.Templates.Count})###templates", DrawTemplates);
        DrawTab("Folders###folders", DrawFolders);
        DrawTab(RulesChanged ? "Rules *###rules" : "Rules###rules", DrawRules);
    }

    private static void DrawTab(string label, Action draw)
    {
        using var tab = ImRaii.TabItem(label);
        if (tab) draw();
    }

    private void DrawHeader()
    {
        Theme.Chip(available ? $"Penumbra: {mods.Count} mods" : "Penumbra not found", available ? Theme.Good : Theme.Bad, "status");

        var buttons = ButtonWidth("Undo last change") + ButtonWidth("Settings") + ImGui.GetStyle().ItemSpacing.X;
        ImGui.SameLine(RightEdge(buttons));
        using (ImRaii.Disabled(config.Undo is null || mover.Running || !available))
            if (ImGui.Button("Undo last change") && config.Undo is { } undo)
                Ask(new Question("Undo last change?", "Undo", () => Restore(undo),
                [
                    (Theme.Text, $"{Count(undo.Paths.Count)} will go back to where they were on {undo.SavedAt.ToLocalTime():g}."),
                    (Theme.Text, undo.Layout is null ? "Folders and separators stay as they are." : "Folders, colors and separators will also go back."),
                    (Theme.TextSoft, "Use Undo again to redo the change."),
                ]));
        if (config.Undo is { } last && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip($"Puts {Count(last.Paths.Count)} back where they were on {last.SavedAt.ToLocalTime():g}.\nUse it again to redo.");
        ImGui.SameLine();
        if (ImGui.Button("Settings")) openSettings();

        if (!available) Wrapped(Theme.Bad, "Penumbra is not installed, not enabled, or its version is not supported.");
        if (mover.Running)
            ImGui.ProgressBar((float)mover.Done / Math.Max(1, mover.Total), new Vector2(-1, 0), $"Moving... {mover.Done}/{mover.Total}");
        else if (message.Length > 0)
            Wrapped(messageIsError ? Theme.Bad : Theme.Good, message);
    }

    private void RefreshMods()
    {
        nextCheck = DateTime.UtcNow.AddSeconds(5);
        available = library.Available;
        if (!available)
        {
            mods = [];
            folderCount = null;
            layout = null;
            return;
        }
        Try("read your mods from Penumbra", () =>
        {
            mods = library.ReadMods();
            folders = new FolderBook(mods.Select(m => m.Path));
            CountFolders();
            layout = ReadLayout();
            CompareTemplates();
        });
    }

    // after: lo que se hace al terminar. Si no se indica, se vuelve a revisar la lista de Sort, porque cambió todo.
    // before: el aspecto actual de la lista, para que Undo lo recupere si el cambio también toca carpetas.
    private void StartMove(Func<IReadOnlyDictionary<string, string>> wanted, Action? after = null, ListLayout? before = null)
    {
        message = "";
        Try("move the mods", () =>
        {
            afterMove = after ?? (() => rescan = scanned);
            if (mover.Start(wanted(), before) > 0) return;
            Say(before is null ? "Nothing to move: everything is already in place." : "Done.");
            FinishMove();
        });
    }

    // Vuelve a un orden guardado (template o Undo): primero los mods y después carpetas, colores y separadores.
    private void Restore(OrderTemplate order)
    {
        var before = order.Layout is null ? null : ReadLayout();
        StartMove(() => order.Compare(library.ReadMods()).Wanted, () =>
        {
            rescan = scanned;
            if (order.Layout is null) return;
            if (before is null)
            {
                Say($"{message} Folder colors and separators can't be restored with this version of Penumbra.", true);
                return;
            }
            var failed = library.OpenFolders().ApplyLayout(order.Layout);
            RefreshMods();
            if (failed.Count == 0) return;
            foreach (var error in failed) log.Warning($"Could not restore {error}");
            Say($"{message} {failed.Count} folder(s) or separator(s) could not be restored. See /xllog for details.", true);
        }, before);
    }

    private ListLayout? ReadLayout()
    {
        try
        {
            return library.OpenFolders().ReadLayout();
        }
        catch (Exception e)
        {
            LogUnsupported(e);
            return null;
        }
    }

    private void FinishMove()
    {
        var after = afterMove;
        afterMove = null;
        if (after is not null) Try("finish the change", after);
    }

    private void OnMoveFinished(MoveResult result)
    {
        RefreshMods();
        foreach (var (mod, error) in result.Failed) log.Warning($"Could not move \"{mod}\": {error}");
        if (result.Failed.Count == 0) Say($"{Count(result.Moved)} moved.");
        else Say($"{Count(result.Moved)} moved, {result.Failed.Count} could not be moved: {string.Join(", ", result.Failed.Take(3).Select(f => f.Mod))}"
                 + $"{(result.Failed.Count > 3 ? "..." : ".")} See /xllog for details.", true);
        FinishMove();
    }

    // Si algo falla, se avisa en la ventana y el detalle va al registro de Dalamud.
    private bool Try(string what, Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception e)
        {
            log.Error(e, $"Could not {what}.");
            Say($"Could not {what}. See /xllog for details.", true);
            return false;
        }
    }

    private void Say(string text, bool error = false)
    {
        message = text;
        messageIsError = error;
    }

    // ---------------------------------------------------------------- Piezas

    private static string Count(int number) => number == 1 ? "1 mod" : $"{number} mods";

    private static string FolderLabel(string folder) => folder.Length == 0 ? "(no folder)" : folder;

    private static float ButtonWidth(string label) => ImGui.CalcTextSize(label).X + 2 * ImGui.GetStyle().FramePadding.X;

    // Posición para SameLine que deja algo de este ancho pegado a la derecha.
    private static float RightEdge(float width) => ImGui.GetContentRegionMax().X - width;

    private static void Colored(Vector4 color, string text)
    {
        using var c = ImRaii.PushColor(ImGuiCol.Text, color);
        ImGui.TextUnformatted(text);
    }

    private static void Wrapped(Vector4 color, string text)
    {
        ImGui.PushTextWrapPos(0);
        Colored(color, text);
        ImGui.PopTextWrapPos();
    }
}
