using System.Runtime.InteropServices;

namespace ScarlettServer.Services.Net;

/// <summary>
/// Players by place: square cells of the map, one table for each routing bucket. Looking for who is near someone
/// only visits the cells that the circle touches. Height does not count here: the caller measures the real distance.
/// </summary>
public sealed class SpatialGrid<T>(double cellMeters = 100)
{
    private readonly record struct Cell(int Bucket, int X, int Y);

    private readonly Dictionary<Cell, List<T>> _cells = [];
    private int _emptied;

    public double CellMeters { get; } = cellMeters;

    public void Clear()
    {
        // Most cells are used again at once, so their lists stay. From time to time the ones left behind go away.
        if (++_emptied % 1024 == 0) _cells.Clear();
        else foreach (List<T> items in _cells.Values) items.Clear();
    }

    public void Add(int bucket, double x, double y, T item)
    {
        ref List<T>? items = ref CollectionsMarshal.GetValueRefOrAddDefault(_cells, new Cell(bucket, Index(x), Index(y)), out _);
        (items ??= []).Add(item);
    }

    /// <summary>Adds to <paramref name="found"/> everything that may be within the radius. It never leaves one out.</summary>
    public void Near(int bucket, double x, double y, double radius, List<T> found)
    {
        int lastX = Index(x + radius), lastY = Index(y + radius);
        for (int cx = Index(x - radius); cx <= lastX; cx++)
        {
            double dx = Gap(x, cx);
            for (int cy = Index(y - radius); cy <= lastY; cy++)
            {
                double dy = Gap(y, cy);
                if (dx * dx + dy * dy <= radius * radius && _cells.TryGetValue(new Cell(bucket, cx, cy), out List<T>? items))
                    found.AddRange(items);
            }
        }
    }

    private int Index(double v) => (int)Math.Floor(v / CellMeters);

    /// <summary>Meters from a coordinate to the nearest side of a cell, zero inside of it.</summary>
    private double Gap(double v, int cell) => Math.Max(0, Math.Max(cell * CellMeters - v, v - (cell + 1) * CellMeters));
}
