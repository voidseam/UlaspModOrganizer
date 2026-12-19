using System.Reflection;
using System.Runtime.Loader;
using UlaspModOrganizer.Library;
using UlaspModOrganizer.Sorting;

namespace UlaspModOrganizer.Tests;

// Contra el Penumbra instalado de verdad: si una actualización cambia lo que se usa, esta prueba lo dice.
// Sin Penumbra instalado no hay nada que comprobar.
public class FolderTreeTests
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private static Assembly? LoadPenumbra()
    {
        var launcher = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XIVLauncher");
        var plugin = Path.Combine(launcher, "installedPlugins", "Penumbra");
        if (!Directory.Exists(plugin)) return null;
        var folder = Directory.GetDirectories(plugin).Where(d => File.Exists(Path.Combine(d, "Penumbra.dll")))
            .MaxBy(d => Version.TryParse(Path.GetFileName(d), out var v) ? v : new Version());
        if (folder is null) return null;

        var context = new PenumbraContext(folder, Path.Combine(launcher, "addon", "Hooks", "dev"));
        return context.LoadFromAssemblyPath(Path.Combine(folder, "Penumbra.dll"));
    }

    // Busca primero en la carpeta de Penumbra: junto a las pruebas hay otra copia de Luna.dll, que no es la suya.
    private sealed class PenumbraContext(params string[] folders) : AssemblyLoadContext("penumbra")
    {
        protected override Assembly? Load(AssemblyName name) =>
            folders.Select(d => Path.Combine(d, name.Name + ".dll")).FirstOrDefault(File.Exists) is { } file ? LoadFromAssemblyPath(file) : null;
    }

    [Fact]
    public void The_way_to_the_folder_list_exists_in_the_installed_Penumbra()
    {
        if (LoadPenumbra() is not { } penumbra) return;
        Assert.NotNull(penumbra.GetType("Penumbra.Api.ModChangedItemAdapter")!.GetProperty("Storage", Any));
        Assert.NotNull(penumbra.GetType("Penumbra.Mods.Manager.ModManager")!.GetField("_communicator", Any));
        var changed = penumbra.GetType("Penumbra.Services.CommunicatorService")!.GetField("ModPathChanged", Any)!;
        Assert.NotNull(changed.FieldType.BaseType!.GetMethod("Enumerate", Any, []));
        Assert.Equal("Luna.BaseFileSystem", penumbra.GetType("Penumbra.Mods.Manager.ModFileSystem")!.BaseType!.FullName);

        // Para las reglas +18.
        var mod = penumbra.GetType("Penumbra.Mods.Mod")!;
        foreach (var name in new[] { "Identifier", "Author", "Description" }) Assert.Equal(typeof(string), mod.GetProperty(name, Any)!.PropertyType);
        foreach (var name in new[] { "ModTags", "LocalTags" }) Assert.Equal(typeof(IReadOnlyList<string>), mod.GetProperty(name, Any)!.PropertyType);
        Assert.NotNull(mod.GetField("Groups", Any));
        var types = penumbra.GetType("Penumbra.Mods.Groups.IModGroup")!;
        foreach (var group in new[] { "SingleModGroup", "MultiModGroup", "ImcModGroup", "CombiningModGroup" }.Select(n => penumbra.GetType($"Penumbra.Mods.Groups.{n}")!))
        {
            Assert.True(types.IsAssignableFrom(group));
            Assert.Equal(typeof(string), ModInfoReader.Property(group, "Name").PropertyType);
            Assert.True(typeof(System.Collections.IEnumerable).IsAssignableFrom(ModInfoReader.Property(group, "Options").PropertyType));
        }
        foreach (var option in new[] { "SingleSubMod", "MultiSubMod", "ImcSubMod", "CombiningSubMod" }.Select(n => penumbra.GetType($"Penumbra.Mods.SubMods.{n}")!))
            Assert.Equal(typeof(string), ModInfoReader.Property(option, "Name").PropertyType);

        // Para distinguir sculpts, tattoos, etc.
        Assert.True(typeof(System.Collections.IEnumerable).IsAssignableFrom(mod.GetProperty("AllDataContainers", Any)!.PropertyType));
        var containers = penumbra.GetType("Penumbra.Mods.SubMods.IModDataContainer")!;
        foreach (var container in new[] { "DefaultSubMod", "SingleSubMod", "MultiSubMod", "CombinedDataContainer" }.Select(n => penumbra.GetType($"Penumbra.Mods.SubMods.{n}")!))
        {
            Assert.True(containers.IsAssignableFrom(container));
            var files = ModInfoReader.Property(container, "Files").PropertyType;
            Assert.True(typeof(System.Collections.IDictionary).IsAssignableFrom(files));
            Assert.NotEqual(typeof(object), files.GetGenericArguments()[0].GetMethod("ToString", [])!.DeclaringType);
        }

        // Para crear separadores.
        var saver = penumbra.GetType("Penumbra.Mods.Manager.ModFileSystem")!.GetField("_saver", Any)!.FieldType;
        Assert.NotNull(saver.GetMethod("ApplySeparator", Any, [typeof(string), typeof(uint?), typeof(long), typeof(bool)]));
        Assert.NotNull(saver.GetMethod("ParseSortMode", Any, [typeof(string)]));
        Assert.Contains(saver.GetMethods(Any), m => m.Name == "ApplyFolder" && m.GetParameters().Length == 2 && m.GetParameters()[1].ParameterType.IsByRef);
        var list = penumbra.GetType("Penumbra.Mods.Manager.ModFileSystem")!;
        foreach (var name in new[] { "DisplayName", "ExpandedColor", "CollapsedColor", "LineColor", "SeparatorState", "SortMode" })
            Assert.Single(list.GetMethods(Any), m => m.Name == $"ChangeFolder{name}" && m.GetParameters().Length == 2);
    }

    // Una lista de carpetas de verdad, hecha con la misma librería que usa Penumbra.
    [Fact]
    public void An_empty_list_can_be_read_and_cleaned()
    {
        if (LoadPenumbra() is not { } penumbra) return;
        var type = penumbra.GetType("Penumbra.Mods.Manager.ModFileSystem")!.BaseType!;
        var cleaner = new FolderTree(Activator.CreateInstance(type, "Test", null, true, null)!);
        Assert.Equal(new FolderCount(0, 0, 0), cleaner.Count());
        Assert.Equal(0, cleaner.RemoveEmpty(true));
        Assert.Empty(cleaner.ReadLines("")!);
        Assert.Empty(cleaner.ReadLayout().Folders);
        Assert.Empty(cleaner.ApplyLayout(new Templates.ListLayout()));
        Assert.Null(cleaner.ReadLines("Nope"));
    }

    [Fact]
    public void A_different_Penumbra_is_reported() =>
        Assert.ThrowsAny<MissingMemberException>(() => FolderTree.FromAdapter(new object()));

    // Ordena como Penumbra: alfabético, sin distinguir mayúsculas.
    [Fact]
    public void Separators_land_right_below_their_folder()
    {
        string[] folders = ["Clothes", "Clothes Old", "Clothes!", "clothes2", "Hair 2020", "★ Fav"];
        foreach (var folder in folders)
        {
            var first = SeparatorName.After(folder, folders);
            var second = SeparatorName.After(folder, [.. folders, first]);
            var order = folders.Append(second).Append(first).Order(StringComparer.OrdinalIgnoreCase).ToList();
            Assert.Equal([folder, first, second], order.Skip(order.IndexOf(folder)).Take(3));
        }
        Assert.True(StringComparer.OrdinalIgnoreCase.Compare(SeparatorName.After(null, folders), "!") < 0);
    }
}
