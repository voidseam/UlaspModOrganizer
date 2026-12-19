using System.Diagnostics;
using UlaspModOrganizer.Library;
using UlaspModOrganizer.Templates;

namespace UlaspModOrganizer.Sorting;

public sealed record MoveResult(int Moved, IReadOnlyList<(string Mod, string Error)> Failed);

// Mueve los mods poco a poco (unos milisegundos por cuadro) para que el juego no se congele con listas grandes.
public sealed class Mover(IModLibrary library, Action<OrderTemplate> saveUndo, Func<DateTime> now)
{
    private readonly Queue<Move> queue = new();
    private readonly Dictionary<string, string> failures = [];
    private Dictionary<string, string> names = [];
    private int moving;

    public bool Running => queue.Count > 0;
    public int Total { get; private set; }
    public int Done => Total - queue.Count;

    public event Action<MoveResult>? Finished;

    // Devuelve cuántos mods se van a mover. El estado anterior se guarda antes de tocar nada.
    // layout: el aspecto actual de la lista, si el cambio también va a tocar carpetas o separadores.
    public int Start(IReadOnlyDictionary<string, string> wanted, ListLayout? layout = null)
    {
        if (Running) throw new InvalidOperationException("Already moving mods.");
        var mods = library.ReadMods();
        var steps = MovePlanner.Plan(mods.ToDictionary(m => m.Directory, m => m.Path), wanted, layout?.Folders.Select(f => f.Path));
        if (steps.Count == 0 && layout is null) return 0;

        var touched = steps.Select(s => s.Directory).ToHashSet();
        saveUndo(OrderTemplate.Capture("", mods.Where(m => touched.Contains(m.Directory)), layout, now()));

        names = mods.ToDictionary(m => m.Directory, m => m.Name);
        failures.Clear();
        foreach (var step in steps) queue.Enqueue(step);
        Total = steps.Count;
        moving = touched.Count;
        return moving;
    }

    public void Step(TimeSpan budget)
    {
        if (!Running) return;
        var clock = Stopwatch.StartNew();
        do
        {
            var step = queue.Dequeue();
            // Un fallo no detiene a los demás; si el siguiente paso del mismo mod sale bien, ya no cuenta.
            if (TryMove(step) is { } error) failures[step.Directory] = error;
            else failures.Remove(step.Directory);
        } while (Running && clock.Elapsed < budget);

        if (!Running)
            Finished?.Invoke(new MoveResult(moving - failures.Count,
                failures.Select(f => (names.GetValueOrDefault(f.Key, f.Key), f.Value)).ToList()));
    }

    private string? TryMove(Move step)
    {
        try
        {
            return library.Move(step.Directory, step.Path);
        }
        catch (Exception e)
        {
            return e.Message;
        }
    }
}
