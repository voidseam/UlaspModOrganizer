using System.Reflection;
using UlaspModOrganizer.Templates;

namespace UlaspModOrganizer.Library;

// Guardar y devolver el aspecto de la lista: carpetas, colores y separadores.
public sealed partial class FolderTree
{
    public ListLayout ReadLayout()
    {
        var layout = new ListLayout();
        Visit(root.GetValue(fileSystem)!);
        return layout;

        void Visit(object folder)
        {
            foreach (var child in Children(folder))
            {
                if (IsSeparator(child))
                    layout.Separators.Add(new SeparatorLine(PathOf(child), ColorOf(child, separatorType, "Color"),
                        (long)FindProperty(separatorType, "CreationDate").GetValue(child)!, (bool)behavesLikeFolder.GetValue(child)!));
                else if (folderType.IsInstanceOfType(child))
                {
                    layout.Folders.Add(new FolderStyle(PathOf(child), (string?)FindProperty(folderType, "DisplayName").GetValue(child),
                        ColorOf(child, folderType, "ExpandedColor"), ColorOf(child, folderType, "CollapsedColor"), ColorOf(child, folderType, "LineColor"),
                        FindProperty(folderType, "SortMode").GetValue(child)?.GetType().Name, (bool)FindProperty(folderType, "DrawAsSeparator").GetValue(child)!));
                    Visit(child);
                }
            }
        }
    }

    // Deja la lista como en layout. Se llama con los mods ya en su sitio. Las carpetas de más se quitan solo si están
    // vacías. Devuelve lo que no se pudo poner; un fallo no detiene el resto.
    public List<string> ApplyLayout(ListLayout layout)
    {
        var failed = new List<string>();
        void Attempt(string path, Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                failed.Add($"{path}: {(e is TargetInvocationException { InnerException: { } inner } ? inner : e).Message}");
            }
        }

        var replaceSeparators = !layout.Separators.ToHashSet().SetEquals(ReadLayout().Separators);
        var keep = layout.Folders.Select(f => f.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Clean(root.GetValue(fileSystem)!);

        foreach (var style in layout.Folders.OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase))
            Attempt(style.Path, () => ApplyStyle(style));
        if (replaceSeparators)
            foreach (var line in layout.Separators)
                Attempt("Separator", () => CreateSeparator(line.Path, line.Color, line.Date, line.AmongFolders));
        return failed;

        void Clean(object folder)
        {
            foreach (var child in Children(folder))
            {
                if (IsSeparator(child))
                {
                    if (replaceSeparators) delete.Invoke(fileSystem, [child]);
                }
                else if (folderType.IsInstanceOfType(child))
                {
                    Clean(child);
                    if (Children(child).Count == 0 && !keep.Contains(PathOf(child))) delete.Invoke(fileSystem, [child]);
                }
            }
        }
    }

    private void ApplyStyle(FolderStyle style)
    {
        var node = FindFolder(style.Path);
        if (node is null)
        {
            // Con los datos vacíos, esta función solo crea la carpeta.
            var apply = Ancestors(Saver.GetType()).SelectMany(t => t.GetMethods(Any)).First(m => m.Name == "ApplyFolder" && m.GetParameters().Length == 2);
            apply.Invoke(Saver, [style.Path, Activator.CreateInstance(apply.GetParameters()[1].ParameterType.GetElementType()!)]);
            node = FindFolder(style.Path) ?? throw new InvalidOperationException("Penumbra could not create the folder.");
        }

        // Estas funciones avisan a Penumbra para que actualice la pantalla y guarde; si el valor ya es ese, no hacen nada.
        Change("ChangeFolderDisplayName", style.DisplayName);
        Change("ChangeFolderExpandedColor", NewColor(style.Expanded));
        Change("ChangeFolderCollapsedColor", NewColor(style.Collapsed));
        Change("ChangeFolderLineColor", NewColor(style.Line));
        Change("ChangeFolderSeparatorState", style.IsSeparator);
        Change("ChangeFolderSortMode", style.SortMode is null ? null : FindMethod(Saver.GetType(), "ParseSortMode", typeof(string)).Invoke(Saver, [style.SortMode]));

        void Change(string function, object? value) => Ancestors(fileSystem.GetType()).SelectMany(t => t.GetMethods(Any))
            .First(m => m.Name == function).Invoke(fileSystem, [node, value]);
    }

    private object Saver => FindField(fileSystem.GetType(), "_saver").GetValue(fileSystem)!;

    private void CreateSeparator(string path, uint? color, long date, bool amongFolders)
    {
        // La función de Penumbra que crea separadores usa tipos que la reflection no puede pasar. Esta, la que usa al
        // cargar los guardados, llama a la misma y sí se puede. Penumbra lo guarda en su archivo como uno propio.
        var apply = FindMethod(Saver.GetType(), "ApplySeparator", typeof(string), typeof(uint?), typeof(long), typeof(bool));
        if (apply.Invoke(Saver, [path, color, date, amongFolders]) is not true)
            throw new InvalidOperationException("Penumbra could not create the separator.");
    }

    // El color es un dato opcional dentro de otro: ColorParameter.Color?.Color.
    private static uint? ColorOf(object node, Type type, string property)
    {
        var parameter = FindProperty(type, property).GetValue(node)!;
        var color = FindProperty(parameter.GetType(), "Color").GetValue(parameter);
        return color is null ? null : (uint)FindProperty(color.GetType(), "Color").GetValue(color)!;
    }

    private object NewColor(uint? color)
    {
        var parameter = FindProperty(folderType, "LineColor").PropertyType;
        if (color is not { } value) return Activator.CreateInstance(parameter)!;
        var inner = Nullable.GetUnderlyingType(FindProperty(parameter, "Color").PropertyType)!;
        return Activator.CreateInstance(parameter, Activator.CreateInstance(inner, value))!;
    }
}
