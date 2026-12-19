namespace UlaspModOrganizer.Sorting;

public sealed record Move(string Directory, string Path);

// Penumbra rechaza un movimiento si el sitio está ocupado. No distingue mayúsculas: "x" y "X" chocan. Aquí se ordenan los pasos para que siempre esté libre.
public static class MovePlanner
{
    // current: dónde está cada mod instalado. wanted: dónde debe quedar cada mod que se mueve.
    public static List<Move> Plan(IReadOnlyDictionary<string, string> current, IReadOnlyDictionary<string, string> wanted,
        IEnumerable<string>? emptyFolders = null)
    {
        var pending = wanted.Where(w => current.TryGetValue(w.Key, out var now) && now != w.Value).ToDictionary();

        // Si el sitio es de un mod que no se mueve (o de otro que va al mismo), se añade un número, como hace Penumbra.
        var final = current.Where(c => !pending.ContainsKey(c.Key)).Select(c => c.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // Tampoco puede llamarse como una carpeta que esté en el mismo sitio.
        final.UnionWith(new FolderBook(current.Values.Concat(pending.Values)).All);
        final.UnionWith(emptyFolders ?? []);
        foreach (var (directory, path) in pending.OrderBy(p => p.Value, StringComparer.Ordinal).ThenBy(p => p.Key, StringComparer.Ordinal).ToList())
        {
            var free = Free(path, final);
            final.Add(free);
            if (free == current[directory]) pending.Remove(directory);
            else pending[directory] = free;
        }

        var occupied = current.Values.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var position = pending.Keys.ToDictionary(d => d, d => current[d]);
        var steps = new List<Move>();

        void Go(string directory, string path)
        {
            occupied.Remove(position[directory]);
            occupied.Add(path);
            position[directory] = path;
            steps.Add(new Move(directory, path));
        }

        while (pending.Count > 0)
        {
            var ready = pending.Where(p => !occupied.Contains(p.Value)).ToList();
            foreach (var (directory, path) in ready)
            {
                Go(directory, path);
                pending.Remove(directory);
            }
            if (ready.Count > 0) continue;

            // Todos se esperan entre sí (A quiere el sitio de B y B el de A): uno se aparta con un nombre temporal.
            var (blocked, target) = pending.First();
            Go(blocked, Free(target, occupied, final));
        }
        return steps;
    }

    private static string Free(string path, params HashSet<string>[] taken)
    {
        if (!taken.Any(t => t.Contains(path))) return path;
        var folder = ModPath.Folder(path);
        var name = ModPath.WithoutNumber(ModPath.Leaf(path));
        for (var i = 2; ; i++)
        {
            var candidate = ModPath.Combine(folder, $"{name} ({i})");
            if (!taken.Any(t => t.Contains(candidate))) return candidate;
        }
    }
}
