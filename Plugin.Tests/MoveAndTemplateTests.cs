using UlaspModOrganizer.Library;
using UlaspModOrganizer.Sorting;
using UlaspModOrganizer.Templates;

namespace UlaspModOrganizer.Tests;

// Se comporta como Penumbra: rechaza un movimiento si el sitio está ocupado.
internal sealed class FakeLibrary(params ModEntry[] mods) : IModLibrary
{
    public Dictionary<string, ModEntry> Mods { get; } = mods.ToDictionary(m => m.Directory);
    public HashSet<string> Broken { get; } = [];
    public bool Available => true;
    public List<ModEntry> ReadMods() => Mods.Values.ToList();
    public Dictionary<string, ModTraits> ReadTraits(IReadOnlySet<string> directories) => [];
        public string? JobOf(string action) => null;
        public string? EmoteOf(string animation) => null;

        public Dictionary<string, ModInfo> ReadInfos() => [];
        public Dictionary<string, HashSet<string>> ReadFiles(IReadOnlySet<string> directories) => [];
    public FolderTree OpenFolders() => throw new NotSupportedException();

    public string? Move(string directory, string path)
    {
        if (Broken.Contains(directory)) return "broken";
        if (Mods.Values.Any(m => m.Directory != directory && m.Path.Equals(path, StringComparison.OrdinalIgnoreCase))) return "occupied";
        Mods[directory] = Mods[directory] with { Path = path };
        return null;
    }
}

public class MoveAndTemplateTests
{
    private static readonly DateTime Now = new(2026, 12, 19);

    private static (FakeLibrary Library, Mover Mover, Func<OrderTemplate?> Undo, Func<MoveResult?> Result) Setup(params ModEntry[] mods)
    {
        var library = new FakeLibrary(mods);
        OrderTemplate? undo = null;
        MoveResult? result = null;
        var mover = new Mover(library, u => undo = u, () => Now);
        mover.Finished += r => result = r;
        return (library, mover, () => undo, () => result);
    }

    private static void Run(Mover mover, IReadOnlyDictionary<string, string> wanted)
    {
        mover.Start(wanted);
        while (mover.Running) mover.Step(TimeSpan.Zero);
    }

    [Fact]
    public void Swap_works()
    {
        var (library, mover, _, result) = Setup(new("1", "A", "F/A"), new("2", "B", "F/B"), new("3", "C", "F/C"));
        Run(mover, new Dictionary<string, string> { ["1"] = "F/B", ["2"] = "F/C", ["3"] = "F/A" });
        Assert.Equal(["F/B", "F/C", "F/A"], new[] { "1", "2", "3" }.Select(d => library.Mods[d].Path));
        Assert.Empty(result()!.Failed);
        Assert.Equal(3, result()!.Moved);
    }

    [Fact]
    public void Occupied_place_gets_a_number()
    {
        var (library, mover, _, _) = Setup(new("1", "X", "Recent/X"), new("2", "X", "Hair/X"), new("3", "X", "Recent/X (2)"));
        Run(mover, new Dictionary<string, string> { ["1"] = "Hair/X", ["3"] = "Hair/X" });
        Assert.Equal("Hair/X", library.Mods["2"].Path);
        Assert.Equal(["Hair/X (2)", "Hair/X (3)"], new[] { library.Mods["1"].Path, library.Mods["3"].Path }.Order());
    }

    [Fact]
    public void Names_that_only_differ_in_case_collide()
    {
        var (library, mover, _, result) = Setup(new("1", "x", "Recent/x"), new("2", "X", "Hair/X"), new("3", "a", "F/a"), new("4", "A", "G/A"));
        Run(mover, new Dictionary<string, string> { ["1"] = "Hair/x", ["3"] = "G/a", ["4"] = "F/A" });
        Assert.Empty(result()!.Failed);
        Assert.Equal(["Hair/x (2)", "Hair/X", "G/a", "F/A"], new[] { "1", "2", "3", "4" }.Select(d => library.Mods[d].Path));
    }

    // En Penumbra un mod y una carpeta no pueden llamarse igual en el mismo sitio.
    [Fact]
    public void A_mod_named_like_a_folder_gets_a_number()
    {
        var (library, mover, _, _) = Setup(new("1", "Rue", "Recent/Rue"), new("2", "B", "Clothes/Rue/B"));
        Run(mover, new Dictionary<string, string> { ["1"] = "Clothes/Rue" });
        Assert.Equal("Clothes/Rue (2)", library.Mods["1"].Path);
    }

    [Fact]
    public void Taking_every_mod_out_can_be_undone()
    {
        var (library, mover, undo, result) = Setup(new("1", "X", "A/X"), new("2", "X", "B/C/X"), new("3", "A", "B/A"), new("4", "Z", "B/Mine"));
        Run(mover, library.ReadMods().ToDictionary(m => m.Directory, m => Sorter.PathIn("", m)));
        Assert.Empty(result()!.Failed);
        Assert.All(library.Mods.Values, m => Assert.DoesNotContain("/", m.Path));
        Assert.Equal("Mine", library.Mods["4"].Path);
        Run(mover, undo()!.Compare(library.ReadMods()).Wanted);
        Assert.Equal(["A/X", "B/C/X", "B/A", "B/Mine"], new[] { "1", "2", "3", "4" }.Select(d => library.Mods[d].Path));
    }

    [Fact]
    public void One_failure_does_not_stop_the_rest()
    {
        var (library, mover, _, result) = Setup(new("1", "A", "A"), new("2", "B", "B"));
        library.Broken.Add("1");
        Run(mover, new Dictionary<string, string> { ["1"] = "F/A", ["2"] = "F/B" });
        Assert.Equal("F/B", library.Mods["2"].Path);
        Assert.Equal(("A", "broken"), Assert.Single(result()!.Failed));
        Assert.Equal(1, result()!.Moved);
    }

    [Fact]
    public void Nothing_to_do_keeps_the_previous_undo()
    {
        var (_, mover, undo, _) = Setup(new ModEntry("1", "A", "F/A"));
        Assert.Equal(0, mover.Start(new Dictionary<string, string> { ["1"] = "F/A", ["gone"] = "F/B" }));
        Assert.Null(undo());
    }

    [Fact]
    public void Undo_goes_back_and_can_be_undone()
    {
        var (library, mover, undo, _) = Setup(new("1", "A", "F/A"), new("2", "B", "F/B"));
        Run(mover, new Dictionary<string, string> { ["1"] = "F/B", ["2"] = "F/A" });
        Run(mover, undo()!.Compare(library.ReadMods()).Wanted);
        Assert.Equal("F/A", library.Mods["1"].Path);
        Run(mover, undo()!.Compare(library.ReadMods()).Wanted);
        Assert.Equal("F/B", library.Mods["1"].Path);
    }

    // Órdenes al azar con nombres repetidos: guardar, revolver y volver debe dejarlo igual.
    [Fact]
    public void Template_restores_the_order()
    {
        var random = new Random(7);
        for (var round = 0; round < 200; round++)
        {
            var mods = new List<ModEntry>();
            for (var i = 0; i < 40; i++)
            {
                var name = $"M{random.Next(8)}";
                var folder = $"F{random.Next(4)}";
                var path = $"{folder}/{name}";
                for (var n = 2; mods.Any(m => m.Path == path); n++) path = $"{folder}/{name} ({n})";
                mods.Add(new ModEntry($"{i}", name, path));
            }
            var (library, mover, _, result) = Setup([.. mods]);
            var template = OrderTemplate.Capture("Mine", mods, null, Now);

            var paths = mods.Select(m => m.Path).ToArray();
            random.Shuffle(paths);
            Run(mover, mods.Zip(paths).ToDictionary(x => x.First.Directory, x => x.Second));
            Assert.Empty(result()!.Failed);
            Assert.Equal(paths, mods.Select(m => library.Mods[m.Directory].Path));

            Run(mover, template.Compare(library.ReadMods()).Wanted);
            Assert.Empty(result()!.Failed);
            foreach (var mod in mods)
            {
                var now = library.Mods[mod.Directory].Path;
                Assert.Equal(ModPath.Folder(mod.Path), ModPath.Folder(now));
                Assert.True(ModPath.HasDefaultName(now, mod.Name));
            }
        }
    }

    [Fact]
    public void Template_ignores_new_and_missing_mods()
    {
        var template = OrderTemplate.Capture("Mine", [new("1", "A", "F/A"), new("2", "B", "F/B")], null, Now);
        var diff = template.Compare([new("1", "A", "Recent/A"), new("3", "C", "Recent/C")]);
        Assert.Equal("F/A", Assert.Single(diff.Wanted).Value);
        Assert.Equal((0, 1, 1), (diff.InPlace, diff.Added, diff.Missing));
    }

    [Fact]
    public void Template_recognizes_a_reinstalled_mod()
    {
        var template = OrderTemplate.Capture("Mine", [new("A", "A", "F/A")], null, Now);
        var diff = template.Compare([new("A (2)", "A", "Recent/A")]);
        Assert.Equal("F/A", diff.Wanted["A (2)"]);
        Assert.Equal((0, 0), (diff.Added, diff.Missing));
    }

    [Fact]
    public void Template_does_not_guess_between_two_reinstalled_mods()
    {
        var template = OrderTemplate.Capture("Mine", [new("A", "A", "F/A")], null, Now);
        var diff = template.Compare([new("A2", "A", "Recent/A"), new("A3", "A", "Recent/A (2)")]);
        Assert.Empty(diff.Wanted);
        Assert.Equal((2, 1), (diff.Added, diff.Missing));
    }

    private static readonly ListLayout Look = new()
    {
        Folders = [new("Clothes", "My clothes", 0xFF112233, null, 0xFF445566, "FoldersFirst", false), new("Empty", null, null, null, null, null, false)],
        Separators = [new("Clothes\u0001", 0xFF00FF00, 123, true), new("2", null, 456, false)],
    };

    private static ListLayout Copy(ListLayout layout) => new() { Folders = [.. layout.Folders], Separators = [.. layout.Separators] };

    // Con los mismos ajustes de JSON que usa Dalamud. Configuration no se puede usar aquí: necesita el juego.
    [Fact]
    public void Template_survives_being_saved_to_disk()
    {
        var settings = new Newtonsoft.Json.JsonSerializerSettings { TypeNameHandling = Newtonsoft.Json.TypeNameHandling.Objects };
        var saved = OrderTemplate.Capture("Mine", [new("1", "A", "Clothes/A")], Look, Now);
        var json = Newtonsoft.Json.JsonConvert.SerializeObject(saved, settings);
        var template = Newtonsoft.Json.JsonConvert.DeserializeObject<OrderTemplate>(json, settings)!;
        Assert.Equal("Clothes/A", template.Paths["1"]);
        Assert.Equal(Look.Folders, template.Layout!.Folders);
        Assert.Equal(Look.Separators, template.Layout.Separators);
    }

    [Fact]
    public void Template_notices_changes_in_folders_and_separators()
    {
        ModEntry[] mods = [new("1", "A", "Clothes/A"), new("2", "B", "New/B")];
        var template = OrderTemplate.Capture("Mine", mods, Look, Now);
        bool InUse(Action<ListLayout> change)
        {
            var now = Copy(Look);
            change(now);
            return template.Compare(mods, now).InUse;
        }

        Assert.True(InUse(_ => { }));
        Assert.True(InUse(l => l.Folders.Add(new("New", null, null, null, null, null, false)))); // tiene un mod dentro
        Assert.False(InUse(l => l.Folders.Add(new("Old", null, null, null, null, null, false)))); // vacía y no es del template
        Assert.False(InUse(l => l.Folders.RemoveAt(1)));
        Assert.False(InUse(l => l.Folders[0] = l.Folders[0] with { Line = null }));
        Assert.False(InUse(l => l.Separators.RemoveAt(0)));
    }

    [Fact]
    public void Undo_is_saved_when_only_the_folders_change()
    {
        var (_, mover, undo, _) = Setup(new ModEntry("1", "A", "A"));
        Assert.Equal(0, mover.Start(new Dictionary<string, string>(), Look));
        Assert.Same(Look, undo()!.Layout);
    }

    [Fact]
    public void A_mod_named_like_an_empty_folder_gets_a_number()
    {
        var (library, mover, _, _) = Setup(new ModEntry("1", "Empty", "Clothes/Empty"));
        mover.Start(new Dictionary<string, string> { ["1"] = "Empty" }, Look);
        while (mover.Running) mover.Step(TimeSpan.Zero);
        Assert.Equal("Empty (2)", library.Mods["1"].Path);
    }
}
