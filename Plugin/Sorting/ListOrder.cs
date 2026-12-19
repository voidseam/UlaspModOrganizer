namespace UlaspModOrganizer.Sorting;

// Cuentas para reordenar una lista arrastrando sus filas.
public static class ListOrder
{
    public static void Move<T>(List<T> list, int from, int to)
    {
        var item = list[from];
        list.RemoveAt(from);
        list.Insert(to, item);
    }

    // Entre qué filas cae el cursor: 0 es antes de la primera. tops: dónde empieza cada fila en la pantalla.
    public static int Gap(IReadOnlyList<float> tops, float rowHeight, float mouse) => tops.Count(top => top + rowHeight / 2 < mouse);

    // La posición final de la fila: al sacarla, las de abajo suben una.
    public static int Target(int from, int gap) => gap > from ? gap - 1 : gap;
}
