namespace UlaspModOrganizer.Sorting;

// Penumbra coloca los separadores por orden alfabético, con un nombre que no se ve. Para dejar uno debajo de una
// carpeta se usa el nombre de la carpeta más un carácter invisible que va antes que cualquier letra, número o espacio.
public static class SeparatorName
{
    private const char First = '\u0001';

    public static string After(string? folder, IEnumerable<string> taken)
    {
        var used = taken.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var name = folder + First;
        while (used.Contains(name)) name += First;
        return name;
    }
}
