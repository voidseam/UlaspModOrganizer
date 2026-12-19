using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;

namespace UlaspModOrganizer.Library;

// De qué job es cada acción y qué emote usa cada animación, según los datos del juego. Se lee una vez, la primera que hace falta.
public sealed class GameActions(IDataManager data)
{
    private Dictionary<string, string>? jobs;
    private Dictionary<string, string>? emotes;

    // key: la animación, por ejemplo "emote_sp/sp04".
    public string? EmoteOf(string key) => (emotes ??= ReadEmotes()).GetValueOrDefault(key);

    private Dictionary<string, string> ReadEmotes()
    {
        var found = new Dictionary<string, string>();
        foreach (var emote in data.GetExcelSheet<Emote>())
            if (emote.Name.ExtractText() is { Length: > 0 } name)
                foreach (var timeline in emote.ActionTimeline)
                    if (timeline.ValueNullable?.Key.ExtractText() is { Length: > 0 } key) found.TryAdd(key, name);
        return found;
    }

    public string? JobOf(string action) => (jobs ??= Read()).GetValueOrDefault(action);

    private Dictionary<string, string> Read()
    {
        var all = data.GetExcelSheet<ClassJob>().ToList();
        // Las clases iniciales cuentan como su job (Archer → Bard), salvo Arcanist, que tiene dos.
        var upgrades = all.Where(j => j.ClassJobParent.RowId != j.RowId).GroupBy(j => j.ClassJobParent.RowId).Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.Single().RowId);
        var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var shared = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var action in data.GetExcelSheet<Lumina.Excel.Sheets.Action>())
        {
            var job = action.ClassJob.RowId;
            if (!action.IsPlayerAction || job == 0) continue;
            if (upgrades.TryGetValue(job, out var upgrade)) job = upgrade;
            if (job >= Abbreviations.Length) continue;
            var name = action.Name.ExtractText();
            if (!found.TryAdd(name, Abbreviations[job]) && found[name] != Abbreviations[job]) shared.Add(name);
        }
        foreach (var name in shared) found.Remove(name); // la usan varios jobs
        return found;
    }

    // En inglés sea cual sea el idioma del juego. El índice es el número del job en el juego.
    private static readonly string[] Abbreviations =
    [
        "", "GLA", "PGL", "MRD", "LNC", "ARC", "CNJ", "THM", "CRP", "BSM", "ARM", "GSM", "LTW", "WVR", "ALC", "CUL", "MIN", "BTN", "FSH", "PLD", "MNK", "WAR",
        "DRG", "BRD", "WHM", "BLM", "ACN", "SMN", "SCH", "ROG", "NIN", "MCH", "DRK", "AST", "SAM", "RDM", "BLU", "GNB", "DNC", "RPR", "SGE", "VPR", "PCT",
    ];
}
