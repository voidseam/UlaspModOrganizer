using System.Reflection;
using Dalamud.Plugin;
using Penumbra.Api.Enums;
using Penumbra.Api.IpcSubscribers;
using UlaspModOrganizer.Sorting;

namespace UlaspModOrganizer.Library;

// Habla con Penumbra mediante su librería oficial. Llamar siempre desde el hilo del juego.
public sealed class PenumbraLibrary(IDalamudPluginInterface pi, GameActions actions) : IModLibrary
{
    private readonly ApiVersion apiVersion = new(pi);
    private readonly GetModList getModList = new(pi);
    private readonly GetModPath getModPath = new(pi);
    private readonly SetModPath setModPath = new(pi);
    private readonly GetChangedItemAdapterDictionary getChangedItems = new(pi);

    // Penumbra da cada prenda como un objeto suyo (EquipItem) que no se puede referenciar desde otro plugin.
    // Su tipo se lee por reflexión; si Penumbra lo cambia, la prenda sale como desconocida y nada se rompe.
    private readonly Dictionary<Type, FieldInfo?> gearFields = [];

    public bool Available
    {
        get
        {
            try
            {
                return apiVersion.Invoke().Breaking == 5;
            }
            catch (Exception)
            {
                return false; // no está instalado o está desactivado
            }
        }
    }

    public List<ModEntry> ReadMods()
    {
        var mods = new List<ModEntry>();
        foreach (var (directory, name) in getModList.Invoke())
        {
            var (result, path, _, _) = getModPath.Invoke(directory);
            if (result == PenumbraApiEc.Success) mods.Add(new ModEntry(directory, name, path));
        }
        return mods;
    }

    public Dictionary<string, ModTraits> ReadTraits(IReadOnlySet<string> directories)
    {
        var traits = new Dictionary<string, ModTraits>();
        foreach (var (directory, items) in getChangedItems.Invoke())
            if (directories.Contains(directory))
                traits[directory] = Classifier.Classify(items.Select(i => new ChangedThing(i.Key, GearType(i.Value))));
        return traits;
    }

    public Dictionary<string, ModInfo> ReadInfos() => ModInfoReader.Read(getChangedItems.Invoke());

    public Dictionary<string, HashSet<string>> ReadFiles(IReadOnlySet<string> directories) => ModInfoReader.ReadFiles(getChangedItems.Invoke(), directories);

    public string? JobOf(string action) => actions.JobOf(action);
    public string? EmoteOf(string animation) => actions.EmoteOf(animation);

    public string? Move(string directory, string path) => setModPath.Invoke(directory, path) switch
    {
        PenumbraApiEc.Success or PenumbraApiEc.NothingChanged => null,
        PenumbraApiEc.ModMissing => "The mod is no longer installed.",
        PenumbraApiEc.PathRenameFailed => $"Penumbra could not move it to \"{path}\".",
        var error => $"Penumbra error: {error}.",
    };

    public FolderTree OpenFolders() => FolderTree.FromAdapter(getChangedItems.Invoke());

    private string? GearType(object? value)
    {
        if (value is null) return null;
        var type = value.GetType();
        if (type.Name != "EquipItem") return null;
        if (!gearFields.TryGetValue(type, out var field)) gearFields[type] = field = type.GetField("Type");
        return field?.GetValue(value)?.ToString() ?? "Unknown";
    }
}
