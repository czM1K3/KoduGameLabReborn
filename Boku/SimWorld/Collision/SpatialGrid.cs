// PORT: new file. Broad phase of the collision system (CollSys), see PORTING_NOTES §9.

using System;
using System.Collections.Generic;

using Microsoft.Xna.Framework;

namespace Boku.SimWorld.Collision
{
    /// <summary>
    /// Sparse hash grid over the XY plane holding axis aligned boxes, identified by the order they
    /// were added in (0, 1, 2, ...). A query returns every box overlapping the given one, in that order,
    /// so a caller walking the result visits things in the same order as a walk over its whole list.
    /// </summary>
    public sealed class SpatialGrid
    {
        private const int kMaxCellsPerItem = 16;
        /// Beyond this a coordinate doesn't get a cell (and can't overflow the cell index).
        private const float kMaxCoordinate = 1.0e6f;

        private struct Item
        {
            public Vector3 Min;
            public Vector3 Max;
            public int X0, Y0, X1, Y1;
            /// Too big (or not finite) for cells: checked by every query.
            public bool Large;
            /// Last query which looked at this item.
            public int Stamp;
        }

        private readonly float invCellSize;
        private Item[] items = new Item[64];
        private int count = 0;
        private int stamp = 0;

        private readonly Dictionary<long, List<int>> cells = new Dictionary<long, List<int>>();
        private readonly List<int> large = new List<int>();
        private readonly List<List<int>> used = new List<List<int>>();
        private readonly Stack<List<int>> spares = new Stack<List<int>>();

        public SpatialGrid(float cellSize)
        {
            invCellSize = 1.0f / cellSize;
        }

        public int Count
        {
            get { return count; }
        }

        public void Clear()
        {
            count = 0;
            large.Clear();
            for (int i = 0; i < used.Count; ++i)
            {
                used[i].Clear();
                spares.Push(used[i]);
            }
            used.Clear();
            cells.Clear();
        }

        /// <summary>
        /// Add a box, its index is the number of boxes added before it.
        /// </summary>
        public void Add(Vector3 min, Vector3 max)
        {
            if (count == items.Length)
            {
                Array.Resize(ref items, count * 2);
            }
            int index = count++;
            items[index].Stamp = 0;
            Place(index, min, max);
        }

        /// <summary>
        /// Move or resize an existing box.
        /// </summary>
        public void Update(int index, Vector3 min, Vector3 max)
        {
            if (items[index].Large)
            {
                large.Remove(index);
            }
            else
            {
                for (int x = items[index].X0; x <= items[index].X1; ++x)
                {
                    for (int y = items[index].Y0; y <= items[index].Y1; ++y)
                    {
                        cells[Key(x, y)].Remove(index);
                    }
                }
            }
            Place(index, min, max);
        }

        /// <summary>
        /// Fill results with the ascending indices, starting at first, of all boxes overlapping
        /// min..max. A query which isn't finite returns everything from first on.
        /// </summary>
        public void Query(Vector3 min, Vector3 max, int first, List<int> results)
        {
            results.Clear();

            if (!IsFinite(min) || !IsFinite(max))
            {
                for (int i = first; i < count; ++i)
                {
                    results.Add(i);
                }
                return;
            }

            int x0, y0, x1, y1;
            // Walking more cells than there are boxes costs more than testing all the boxes.
            if (!CellRange(min, max, out x0, out y0, out x1, out y1)
                || (long)(x1 - x0 + 1) * (y1 - y0 + 1) > count - first)
            {
                for (int i = first; i < count; ++i)
                {
                    if (Overlaps(ref items[i], ref min, ref max))
                    {
                        results.Add(i);
                    }
                }
                return;
            }

            ++stamp;
            for (int x = x0; x <= x1; ++x)
            {
                for (int y = y0; y <= y1; ++y)
                {
                    List<int> cell;
                    if (cells.TryGetValue(Key(x, y), out cell))
                    {
                        Collect(cell, first, ref min, ref max, results);
                    }
                }
            }
            Collect(large, first, ref min, ref max, results);
            results.Sort();
        }

        private void Collect(List<int> source, int first, ref Vector3 min, ref Vector3 max, List<int> results)
        {
            for (int i = 0; i < source.Count; ++i)
            {
                int index = source[i];
                if (index >= first && items[index].Stamp != stamp)
                {
                    items[index].Stamp = stamp;
                    if (Overlaps(ref items[index], ref min, ref max))
                    {
                        results.Add(index);
                    }
                }
            }
        }

        private void Place(int index, Vector3 min, Vector3 max)
        {
            if (!IsFinite(min) || !IsFinite(max))
            {
                min = new Vector3(float.NegativeInfinity);
                max = new Vector3(float.PositiveInfinity);
            }
            items[index].Min = min;
            items[index].Max = max;

            int x0, y0, x1, y1;
            bool isLarge = !CellRange(min, max, out x0, out y0, out x1, out y1)
                || (long)(x1 - x0 + 1) * (y1 - y0 + 1) > kMaxCellsPerItem;
            items[index].Large = isLarge;
            if (isLarge)
            {
                large.Add(index);
                return;
            }

            items[index].X0 = x0;
            items[index].Y0 = y0;
            items[index].X1 = x1;
            items[index].Y1 = y1;
            for (int x = x0; x <= x1; ++x)
            {
                for (int y = y0; y <= y1; ++y)
                {
                    long key = Key(x, y);
                    List<int> cell;
                    if (!cells.TryGetValue(key, out cell))
                    {
                        cell = spares.Count > 0 ? spares.Pop() : new List<int>();
                        used.Add(cell);
                        cells.Add(key, cell);
                    }
                    cell.Add(index);
                }
            }
        }

        private bool CellRange(Vector3 min, Vector3 max, out int x0, out int y0, out int x1, out int y1)
        {
            if (!(min.X >= -kMaxCoordinate && min.Y >= -kMaxCoordinate
                && max.X <= kMaxCoordinate && max.Y <= kMaxCoordinate))
            {
                x0 = y0 = x1 = y1 = 0;
                return false;
            }
            x0 = (int)MathF.Floor(min.X * invCellSize);
            y0 = (int)MathF.Floor(min.Y * invCellSize);
            x1 = (int)MathF.Floor(max.X * invCellSize);
            y1 = (int)MathF.Floor(max.Y * invCellSize);
            return true;
        }

        private static long Key(int x, int y)
        {
            return ((long)x << 32) | (uint)y;
        }

        private static bool IsFinite(Vector3 v)
        {
            return float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
        }

        private static bool Overlaps(ref Item item, ref Vector3 min, ref Vector3 max)
        {
            return item.Min.X <= max.X && item.Max.X >= min.X
                && item.Min.Y <= max.Y && item.Max.Y >= min.Y
                && item.Min.Z <= max.Z && item.Max.Z >= min.Z;
        }

        /// <summary>
        /// Box around a sphere or axis aligned ellipsoid of the given radii moving from start to end.
        /// </summary>
        public static void SweptBox(Vector3 start, Vector3 end, Vector3 radii, float margin,
            out Vector3 min, out Vector3 max)
        {
            Vector3 pad = new Vector3(
                Math.Abs(radii.X) + margin,
                Math.Abs(radii.Y) + margin,
                Math.Abs(radii.Z) + margin);
            min = Vector3.Min(start, end) - pad;
            max = Vector3.Max(start, end) + pad;
        }
    }
}
