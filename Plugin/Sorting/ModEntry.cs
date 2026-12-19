namespace UlaspModOrganizer.Sorting;

// Un mod instalado. Directory es su carpeta en el disco (lo identifica); Path, su sitio en la lista de Penumbra.
public sealed record ModEntry(string Directory, string Name, string Path);

// Algo que cambia un mod, según Penumbra. Gear: tipo de prenda (Body, Finger, Sword...) o null si no es equipo.
public sealed record ChangedThing(string Name, string? Gear = null);

public enum ModKind
{
    Any, // solo para las reglas: cualquier mod
    Clothes,
    Accessories,
    Weapons,
    Hair,
    Face,
    Body,
    EarsAndTails,
    Emotes,
    Actions,
    Companions,
    Interface,

    // Más concretos que Face y Body (ver LookClassifier). Van al final: las reglas guardadas usan el número.
    Sculpts,
    Makeup,
    Eyes,
    Skins,
    Tattoos,

    // Salen de las rutas de los archivos (ver FileKinds).
    Idles,
    BattlePoses,
    Animations,
    Npcs,
    Music,
    Sounds,
    Vfx,
    World,

    Other, // solo para las reglas: lo que ninguna otra regla recogió
}
