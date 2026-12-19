using System.Text.RegularExpressions;

namespace UlaspModOrganizer.Sorting;

public sealed record Job(string Short, string Name);

// De qué job es un mod de acciones, VFX o poses de combate. Se mira, por orden: las rutas de sus archivos (llevan el código
// del arma o del job, como "2bw_bard"), su nombre y las acciones que cambia.
public static partial class JobFinder
{
    public static readonly Job[] All =
    [
        new("PLD", "Paladin"), new("WAR", "Warrior"), new("DRK", "Dark Knight"), new("GNB", "Gunbreaker"),
        new("WHM", "White Mage"), new("SCH", "Scholar"), new("AST", "Astrologian"), new("SGE", "Sage"),
        new("MNK", "Monk"), new("DRG", "Dragoon"), new("NIN", "Ninja"), new("SAM", "Samurai"), new("RPR", "Reaper"), new("VPR", "Viper"),
        new("BRD", "Bard"), new("MCH", "Machinist"), new("DNC", "Dancer"),
        new("BLM", "Black Mage"), new("SMN", "Summoner"), new("RDM", "Red Mage"), new("PCT", "Pictomancer"), new("BLU", "Blue Mage"),
        new("FSH", "Fisher"),
    ];

    private static readonly Dictionary<string, string[]> Codes = new()
    {
        ["swd"] = ["PLD"], ["2ax"] = ["WAR"], ["wax"] = ["WAR"], ["2sw"] = ["DRK"], ["2gb"] = ["GNB"],
        ["cnj"] = ["WHM"], ["stf"] = ["WHM"], ["2gl"] = ["AST"], ["2ff"] = ["SGE"],
        ["clw"] = ["MNK"], ["wgp"] = ["MNK"], ["2sp"] = ["DRG"], ["dgr"] = ["NIN"], ["wdg"] = ["NIN"], ["nin"] = ["NIN"], ["2kt"] = ["SAM"], ["2km"] = ["RPR"],
        ["2bw"] = ["BRD"], ["wbw"] = ["BRD"], ["2gn"] = ["MCH"], ["chk"] = ["DNC"],
        ["thm"] = ["BLM"], ["jst"] = ["BLM"], ["2rp"] = ["RDM"], ["brs"] = ["PCT"], ["rod"] = ["BLU"], ["fsh"] = ["FSH"],
        // Estos dos comparten arma y archivos.
        ["2bk"] = ["SMN", "SCH"], ["swl"] = ["SMN", "SCH"],
    };

    [GeneratedRegex(@"^(?:chara/action/|chara/human/c\d+/animation/|vfx/(?:action|ws|limitbreak)/).*?(?<=[/_])(swd|2ax|wax|2sw|2gb|cnj|stf|2gl|2ff|clw|wgp|2sp|dgr|wdg|nin|2kt|2km|2bw|wbw|2gn|chk|thm|jst|2rp|brs|rod|fsh|2bk|swl)(?=[/_\d])")]
    private static partial Regex Code();

    public static bool HasCode(string file) => Code().IsMatch(file);

    // Varios: el mod es de más de un job y elige el jugador. Ninguno: no se sabe. jobOf: el job de una acción del juego.
    public static List<Job> Find(string name, IEnumerable<string> files, IEnumerable<string> actions, Func<string, string?>? jobOf = null)
    {
        var votes = new Dictionary<string, double>();
        foreach (var file in files)
            if (Code().Match(file) is { Success: true } match)
                foreach (var job in Codes[match.Groups[1].Value])
                    votes[job] = votes.GetValueOrDefault(job) + 1.0 / Codes[match.Groups[1].Value].Length;
        var found = Winners(votes);
        if (found.Count == 1) return found;

        var named = All.Where(j => Regex.IsMatch(name, $@"(?<![A-Za-z]){j.Short}(?![A-Za-z])") || FolderWords.Contains(name, j.Name)).ToList();
        if (found.Count > 0) named = named.Intersect(found).ToList();
        if (named.Count == 1) return named;

        if (jobOf is not null)
        {
            var byAction = Winners(actions.Select(jobOf).OfType<string>().GroupBy(j => j).ToDictionary(g => g.Key, g => (double)g.Count()));
            if (found.Count > 0) byAction = byAction.Intersect(found).ToList();
            if (byAction.Count == 1 || found.Count == 0) return byAction;
        }
        return found;
    }

    // Uno solo si es casi todo; si no, los que tengan una parte que cuente.
    private static List<Job> Winners(Dictionary<string, double> votes)
    {
        var total = votes.Values.Sum();
        var sorted = votes.OrderByDescending(v => v.Value).ThenBy(v => v.Key).ToList();
        if (sorted.Count > 0 && sorted[0].Value >= 0.7 * total) sorted = sorted[..1];
        return sorted.Where(v => v.Value >= 0.1 * total).Select(v => Array.Find(All, j => j.Short == v.Key)).OfType<Job>().ToList();
    }
}
