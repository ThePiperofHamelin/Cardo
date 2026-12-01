using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Mirrorhold.E0
{
    public static class DistrictArtwork
    {
        private const string Folder = "DistrictArt/";
        private static readonly Vector2Int[] Edges = { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };
        // Masks are ordered clockwise from north. These are the Port empties in the artist's FBXs.
        private static readonly int[] Masks = { 10, 6, 14, 15, 2 };
        private static readonly string[] Roads = { "R01_Straight", "R02_Corner", "R03_TJunction", "R04_Crossroad", "R05_DeadEnd" };
        private static readonly string[] Pipes = { "P01_Straight", "P02_Elbow", "P03_Tee", "P04_Cross", "P05_EndCap" };

        public static string ModelFor(Plot plot) => plot.Use switch
        {
            PlotUse.Housing => plot.Definition.width == 1 || plot.Id == "row-houses" ? "RoadsideHome" : "EstateHome",
            PlotUse.Shops => "Market",
            PlotUse.Reserved => "PavedPad",
            _ => plot.Use.ToString()
        };

        private static GameObject InstantiateModel(string key, Transform parent)
        {
            var asset = Resources.Load<GameObject>(Folder + key);
            if (!asset) throw new InvalidOperationException("Missing district art " + key);
            var model = Object.Instantiate(asset, parent, false);
            model.name = key;
            return model;
        }

        public static void PlacePlot(Plot p, Transform parent, float unit)
        {
            if (p.Use == PlotUse.Housing)
            {
                // Use the original house scale. Larger parcels contain a row or courtyard of homes.
                int columns = p.Definition.width;
                int rows = p.Definition.depth >= 3 ? 2 : 1;
                for (int row = 0; row < rows; row++)
                    for (int col = 0; col < columns; col++)
                    {
                        var home = InstantiateModel(ModelFor(p), parent).transform;
                        var b = home.GetComponent<MeshFilter>().sharedMesh.bounds;
                        float lotDepth = p.Definition.depth * unit / rows;
                        float fit = Mathf.Min(unit / 10f * 1.25f, unit * .92f / b.size.x, lotDepth * .9f / b.size.z);
                        home.localScale = Vector3.one * fit;
                        home.localPosition = new Vector3((col+.5f-columns*.5f)*unit, .09f-b.min.y*fit, (row+.5f-rows*.5f)*lotDepth);
                    }
                return;
            }
            var model = InstantiateModel(ModelFor(p), parent).transform;
            var bounds = model.GetComponent<MeshFilter>().sharedMesh.bounds;
            float width = p.Definition.width * unit, depth = p.Definition.depth * unit;
            var center = new Vector3(bounds.center.x, 0f, bounds.center.z);
            var target = Vector3.zero;
            float scale = Mathf.Min((width - .3f) / bounds.size.x, (depth - .3f) / bounds.size.z);
            if (p.HasEntrance)
            {
                // The compiled building includes its artist-authored driveway. Put its outer Port0 on the grid seam.
                var port = model.GetChild(0).localPosition;
                center = new Vector3(port.x, 0, port.z);
                float along = (p.Definition.gateOffset + .5f) * unit;
                switch (p.Definition.entrance)
                {
                    case "N": target = new Vector3(along - width/2f, 0, depth/2f); break;
                    case "S": target = new Vector3(along - width/2f, 0, -depth/2f); break;
                    case "E": target = new Vector3(width/2f, 0, along - depth/2f); break;
                    case "W": target = new Vector3(-width/2f, 0, along - depth/2f); break;
                }
                scale = Mathf.Min(scale, AvailableScale(center.x - bounds.min.x, target.x + width/2f),
                    AvailableScale(bounds.max.x - center.x, width/2f - target.x),
                    AvailableScale(center.z - bounds.min.z, target.z + depth/2f),
                    AvailableScale(bounds.max.z - center.z, depth/2f - target.z));
                target.y = .065f + .12f * (unit / 10f) - port.y * scale;
            }
            else target.y = .09f - bounds.min.y * scale;
            model.localScale = Vector3.one * scale;
            model.localPosition = target - center * scale;
        }

        private static float AvailableScale(float span, float space) => span > .02f && space > .01f ? space / span : float.PositiveInfinity;

        public static int RoadMask(DistrictBoard board, Vector2Int cell)
        {
            int mask = 0;
            for (int i = 0; i < Edges.Length; i++)
            {
                var next = cell + Edges[i];
                if (board.StreetAt(next) != Street.None || !board.Extent.Contains(next))
                    mask |= 1 << i;
                else
                {
                    var plot = board.At(next);
                    if (plot != null && plot.HasEntrance && plot.EntranceCell == next && plot.Approach == cell)
                        mask |= 1 << i;
                }
            }
            return mask;
        }

        private static Transform Module(Transform parent, int mask, bool pipe, float unit, Vector3 localPosition)
        {
            for (int i = 0; i < Masks.Length; i++)
            {
                int turned = Masks[i];
                for (int turn = 0; turn < 4; turn++)
                {
                    if (turned == mask)
                    {
                        var t = InstantiateModel((pipe ? Pipes : Roads)[i], parent).transform;
                        t.localPosition = localPosition;
                        t.localRotation = Quaternion.Euler(0, turn * 90, 0);
                        t.localScale = Vector3.one * (unit / 10f);
                        return t;
                    }
                    turned = ((turned << 1) | (turned >> 3)) & 15;
                }
            }
            throw new InvalidOperationException("Unsupported port mask " + mask);
        }

        public static Transform PlaceDiverter(Transform parent, Vector3 position, float unit, int ports)
            => Module(parent, ports, true, unit, position);

        public static void RefreshRoads(DistrictBoard board, Transform streets, float unit)
        {
            foreach (var c in board.Extent.allPositionsWithin)
            {
                if (board.StreetAt(c) == Street.None) continue;
                int mask = RoadMask(board, c);
                string cellName = ((char)('A' + c.x)).ToString() + (board.Extent.height - c.y);
                var cell = streets.Find(cellName);
                if (!cell)
                {
                    cell = new GameObject(cellName).transform;
                    cell.SetParent(streets, false);
                    cell.localPosition = new Vector3((c.x + .5f)*unit, .065f, (c.y + .5f)*unit);
                }
                string name = "Ports " + mask;
                if (cell.Find(name)) continue;
                if (cell.childCount > 0)
                {
                    var old = cell.GetChild(0).gameObject;
                    old.SetActive(false);
                    old.transform.SetParent(null, false);
                    if (Application.isPlaying) Object.Destroy(old); else Object.DestroyImmediate(old);
                }
                Module(cell, mask, false, unit, Vector3.zero).name = name;
            }
        }

        public static Transform PlacePipe(Transform group, Site[] route, float unit, float height, string coating, Vector2Int? breakCell = null, Vector2Int? inspectionCell = null, Vector2Int? junctionCell = null)
        {
            var ports = new Dictionary<Vector2Int,int>();
            for (int i = 1; i < route.Length; i++)
            {
                var c = route[i - 1].Cell;
                var end = route[i].Cell;
                var delta = end - c;
                var dir = new Vector2Int(Math.Sign(delta.x), Math.Sign(delta.y));
                int edge = Array.IndexOf(Edges, dir);
                if (edge < 0) throw new ArgumentException("Pipe segments must follow a grid axis.");
                while (c != end)
                {
                    var next = c + dir;
                    ports.TryGetValue(c, out int prevMask);
                    ports.TryGetValue(next, out int nextMask);
                    ports[c] = prevMask | (1 << edge);
                    ports[next] = nextMask | (1 << ((edge + 2) % 4));
                    c = next;
                }
            }
            Transform inspected = null;
            var pipeMaterial = Resources.Load<Material>(Folder + coating);
            if (!pipeMaterial) throw new InvalidOperationException("Missing survey coating " + coating);
            foreach (var entry in ports)
            {
                var c = entry.Key;
                if (c == junctionCell) continue;
                var t = Module(group, entry.Value, true, unit, new Vector3((c.x+.5f)*unit, height, (c.y+.5f)*unit));
                var renderer = t.GetComponent<MeshRenderer>();
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                    if (materials[i].name == "Pipe") materials[i] = pipeMaterial;
                renderer.sharedMaterials = materials;
                // Keep a visible break at the surveyed failure on the old line.
                if (breakCell == c) t.localScale *= .65f;
                if (inspectionCell == c) inspected = t;
            }
            return inspected;
        }
    }
}
