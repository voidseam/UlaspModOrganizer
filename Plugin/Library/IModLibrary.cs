using UlaspModOrganizer.Sorting;

namespace UlaspModOrganizer.Library;

// Lo que el plugin necesita de Penumbra. Las pruebas usan uno falso.
public interface IModLibrary
{
    bool Available { get; }
    List<ModEntry> ReadMods();
    Dictionary<string, ModTraits> ReadTraits(IReadOnlySet<string> directories);

    // Autor, descripción y etiquetas de todos los mods. Lanza un error si esta versión de Penumbra no lo permite.
    Dictionary<string, ModInfo> ReadInfos();

    // Los archivos del juego que cambian esos mods. Lanza un error si esta versión de Penumbra no lo permite.
    Dictionary<string, HashSet<string>> ReadFiles(IReadOnlySet<string> directories);

    // Las siglas del job de una acción del juego, o null si no es de uno solo.
    string? JobOf(string action);

    // El nombre del emote que usa una animación del juego ("emote_sp/sp04").
    string? EmoteOf(string animation);

    // Cambia el sitio de un mod en la lista. Devuelve null si salió bien, o el motivo si no.
    string? Move(string directory, string path);

    // Para quitar carpetas. Lanza un error si esta versión de Penumbra no lo permite.
    FolderTree OpenFolders();
}
