using System.Collections;
using System.Reflection;

namespace UlaspModOrganizer.Library;

// Total: todas las carpetas. Empty: las que no tienen ningún mod dentro, ni en sus subcarpetas.
public sealed record FolderCount(int Total, int Empty, int Separators);

// Las carpetas y separadores de la lista de Penumbra. La API oficial no permite tocarlos, así que se usa por su
// nombre (reflection) la misma función interna que usa Penumbra. Si una actualización la cambia, el constructor lanza
// un error y no se toca nada. Un mod nunca se borra: solo se borra lo que es separador o carpeta sin mods.
public sealed partial class FolderTree
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private readonly object fileSystem;
    private readonly Type folderType;
    private readonly Type separatorType;
    private readonly PropertyInfo root;
    private readonly PropertyInfo children;
    private readonly PropertyInfo fullPath;
    private readonly PropertyInfo behavesLikeFolder;
    private readonly MethodInfo delete;

    public FolderTree(object fileSystem)
    {
        this.fileSystem = fileSystem;
        var type = BaseFileSystem(fileSystem.GetType());
        folderType = FindType(type.Assembly, "Luna.IFileSystemFolder");
        separatorType = FindType(type.Assembly, "Luna.IFileSystemSeparator");
        root = FindProperty(type, "Root");
        children = FindProperty(folderType, "Children");
        var nodeType = FindType(type.Assembly, "Luna.IFileSystemNode");
        fullPath = FindProperty(nodeType, "FullPath");
        behavesLikeFolder = FindProperty(nodeType, "BehavesLikeFolder");
        delete = FindMethod(type, "Delete", nodeType);
    }

    // Llega a la lista de carpetas desde el objeto que Penumbra comparte por su API: el gestor de mods avisa
    // de sus cambios a la lista de carpetas, así que ella está entre los que escuchan ese aviso.
    public static FolderTree FromAdapter(object adapter)
    {
        var mods = FindProperty(adapter.GetType(), "Storage").GetValue(adapter)!;
        var communicator = FindField(mods.GetType(), "_communicator").GetValue(mods)!;
        var changed = FindField(communicator.GetType(), "ModPathChanged").GetValue(communicator)!;
        var listeners = (IEnumerable)FindMethod(changed.GetType(), "Enumerate").Invoke(changed, null)!;
        var fileSystem = listeners.Cast<Delegate>().Select(d => d.Target).FirstOrDefault(t => t?.GetType().Name == "ModFileSystem")
                         ?? throw new MissingMemberException("Penumbra's folder list was not found.");
        return new FolderTree(fileSystem);
    }

    public FolderCount Count()
    {
        int total = 0, empty = 0, separators = 0;
        Visit(root.GetValue(fileSystem)!);
        return new FolderCount(total, empty, separators);

        // Devuelve si hay algún mod dentro.
        bool Visit(object folder)
        {
            var hasMods = false;
            foreach (var child in Children(folder))
            {
                if (separatorType.IsInstanceOfType(child)) separators++;
                else if (folderType.IsInstanceOfType(child))
                {
                    total++;
                    if (Visit(child)) hasMods = true;
                    else empty++;
                }
                else hasMods = true;
            }
            return hasMods;
        }
    }

    // Devuelve cuántas carpetas y separadores quitó. Sin separators, una carpeta con un separador dentro se queda.
    public int RemoveEmpty(bool separators)
    {
        var removed = 0;
        Visit(root.GetValue(fileSystem)!);
        return removed;

        // Primero lo de dentro: al volver, si la carpeta quedó sin nada, se puede quitar.
        void Visit(object folder)
        {
            foreach (var child in Children(folder))
            {
                if (separatorType.IsInstanceOfType(child))
                {
                    if (separators) Delete(child);
                }
                else if (folderType.IsInstanceOfType(child))
                {
                    Visit(child);
                    if (Children(child).Count == 0) Delete(child);
                }
            }
        }

        void Delete(object node)
        {
            delete.Invoke(fileSystem, [node]);
            removed++;
        }
    }

    // Una copia: borrar cambia la lista original mientras se recorre.
    private List<object> Children(object folder) => ((IEnumerable)children.GetValue(folder)!).Cast<object>().ToList();

    private static Type BaseFileSystem(Type type)
    {
        for (var t = type; t is not null; t = t.BaseType)
            if (t.FullName == "Luna.BaseFileSystem") return t;
        throw new MissingMemberException($"{type.FullName} is not a known folder list.");
    }

    private static Type FindType(Assembly assembly, string name) =>
        assembly.GetType(name) ?? throw new MissingMemberException($"Penumbra type not found: {name}");

    // Los campos privados de una clase base no salen al buscar en la clase hija: se sube por la herencia.
    internal static FieldInfo FindField(Type type, string name) =>
        Ancestors(type).Select(t => t.GetField(name, Any)).FirstOrDefault(f => f is not null) ?? throw new MissingFieldException(type.FullName, name);

    internal static PropertyInfo FindProperty(Type type, string name) =>
        Ancestors(type).Select(t => t.GetProperty(name, Any)).FirstOrDefault(p => p is not null) ?? throw new MissingMemberException(type.FullName, name);

    private static MethodInfo FindMethod(Type type, string name, params Type[] parameters) =>
        Ancestors(type).Select(t => t.GetMethod(name, Any, parameters)).FirstOrDefault(m => m is not null) ?? throw new MissingMethodException(type.FullName, name);

    private static IEnumerable<Type> Ancestors(Type type)
    {
        for (var t = type; t is not null; t = t.BaseType) yield return t;
    }
}
