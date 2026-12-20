using Dalamud.Configuration;
using UlaspModOrganizer.Sorting;
using UlaspModOrganizer.Templates;

namespace UlaspModOrganizer;

// Ajustes, reglas y templates. Dalamud los escribe en la carpeta de configuración de los plugins.
[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public const int CurrentVersion = 2;
    public int Version { get; set; } = CurrentVersion;

    public void Migrate()
    {
        if (Version < 2) SortRule.KeepOldMeaning((Rules ?? []).Concat(RulePresets.SelectMany(p => p.Rules)));
        Version = CurrentVersion;
    }

    // Tema de colores de las ventanas (nombre de ThemePresets).
    public string ThemeName { get; set; } = Windows.ThemePresets.Default.Name;

    // Las reglas NSFW están apagadas hasta que el jugador las activa en los ajustes.
    public bool NsfwRules { get; set; }

    // Mods (por su carpeta en el disco) que el jugador marcó como "Not NSFW".
    public HashSet<string> NotNsfw { get; set; } = [];

    // Carpeta que se revisa en la pestaña Sort. "*" = todos los mods, "" = los que están sueltos, null = sin elegir.
    public string? Source { get; set; }

    // En la tabla de Sort, primero los mods sin carpeta y los dudosos.
    public bool UncertainFirst { get; set; } = true;

    // Empieza en null a propósito: con valores aquí, al cargar se sumarían a los guardados.
    public List<SortRule>? Rules { get; set; }

    // Palabras creadas para las reglas, para volver a elegirlas aunque ahora no se usen.
    public List<string> Words { get; set; } = [];
    public List<string> Tags { get; set; } = [];

    // Juegos de reglas guardados con nombre, para cambiar entre ellos o compartirlos.
    public List<RulePreset> RulePresets { get; set; } = [];

    // El preset en uso. Rules es siempre una copia de sus reglas.
    public string? ActivePreset { get; set; }

    public List<OrderTemplate> Templates { get; set; } = [];

    // Dónde estaban los mods antes del último cambio.
    public OrderTemplate? Undo { get; set; }
}
