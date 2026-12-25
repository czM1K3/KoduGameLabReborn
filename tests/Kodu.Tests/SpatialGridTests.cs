using System;
using System.Collections.Generic;
using Boku.Common;
using Boku.SimWorld.Collision;
using Microsoft.Xna.Framework;
using Xunit;

namespace Kodu.Tests
{
    public class SpatialGridTests
    {
        private static float Range(Random random, float min, float max)
        {
            return min + (float)random.NextDouble() * (max - min);
        }

        private static Vector3 Point(Random random, float size)
        {
            return new Vector3(Range(random, -size, size), Range(random, -size, size), Range(random, 0, 8));
        }

        private static void Box(Random random, out Vector3 min, out Vector3 max)
        {
            min = Point(random, 60);
            // Mostly actor sized, some spanning many cells.
            float size = random.Next(20) == 0 ? 40 : 3;
            max = min + new Vector3(Range(random, 0, size), Range(random, 0, size), Range(random, 0, size));
        }

        [Fact]
        public void QueryMatchesScanningAllBoxes()
        {
            var random = new Random(1);
            var grid = new SpatialGrid(4);
            var boxes = new List<(Vector3 Min, Vector3 Max)>();
            var results = new List<int>();

            for (int round = 0; round < 20; ++round)
            {
                grid.Clear();
                boxes.Clear();
                for (int i = 0; i < 500; ++i)
                {
                    Box(random, out Vector3 min, out Vector3 max);
                    grid.Add(min, max);
                    boxes.Add((min, max));
                }
                for (int i = 0; i < 100; ++i)
                {
                    int index = random.Next(boxes.Count);
                    Box(random, out Vector3 min, out Vector3 max);
                    grid.Update(index, min, max);
                    boxes[index] = (min, max);
                }
                for (int i = 0; i < 200; ++i)
                {
                    Box(random, out Vector3 min, out Vector3 max);
                    int first = random.Next(2) == 0 ? 0 : random.Next(boxes.Count + 1);
                    var expected = new List<int>();
                    for (int box = first; box < boxes.Count; ++box)
                    {
                        if (boxes[box].Min.X <= max.X && boxes[box].Max.X >= min.X
                            && boxes[box].Min.Y <= max.Y && boxes[box].Max.Y >= min.Y
                            && boxes[box].Min.Z <= max.Z && boxes[box].Max.Z >= min.Z)
                        {
                            expected.Add(box);
                        }
                    }
                    grid.Query(min, max, first, results);
                    Assert.Equal(expected, results);
                }
            }
        }

        [Fact]
        public void NotFiniteValuesAreNeverLeftOut()
        {
            var grid = new SpatialGrid(4);
            var results = new List<int>();
            grid.Add(Vector3.Zero, Vector3.One);
            grid.Add(new Vector3(float.NaN), Vector3.One);
            grid.Add(new Vector3(500), new Vector3(501));

            grid.Query(new Vector3(100), new Vector3(101), 0, results);
            Assert.Equal(new[] { 1 }, results);

            grid.Query(new Vector3(float.NaN), Vector3.One, 1, results);
            Assert.Equal(new[] { 1, 2 }, results);
        }

        /// <summary>
        /// Whenever the test CollSys runs between two movers reports a hit, their boxes must overlap.
        /// </summary>
        [Fact]
        public void SweptBoxesOverlapWhenEllipsoidsHit()
        {
            var random = new Random(2);
            int hits = 0;
            for (int i = 0; i < 200000; ++i)
            {
                Vector3 start0 = Point(random, 5), end0 = start0 + Point(random, 2) - new Vector3(0, 0, 4);
                Vector3 start1 = Point(random, 5), end1 = start1 + Point(random, 2) - new Vector3(0, 0, 4);
                Vector3 radii0 = new Vector3(Range(random, 0.1f, 2)), radii1 = new Vector3(Range(random, 0.1f, 2), Range(random, 0.1f, 2), Range(random, 0.1f, 2));

                Vector3 position = Vector3.Zero, normal = Vector3.UnitZ;
                float t = -1;
                if (!SweptPrims.SweptEllipsoidSweptEllipsoid(start0, end0, radii0, start1, end1, radii1, ref position, ref normal, ref t))
                {
                    continue;
                }
                ++hits;
                SpatialGrid.SweptBox(start0, end0, radii0, 0.1f, out Vector3 min0, out Vector3 max0);
                SpatialGrid.SweptBox(start1, end1, radii1, 0.1f, out Vector3 min1, out Vector3 max1);
                Assert.True(new BoundingBox(min0, max0).Intersects(new BoundingBox(min1, max1)));
            }
            Assert.True(hits > 1000, "too few hits to mean anything: " + hits);
        }
    }
}
