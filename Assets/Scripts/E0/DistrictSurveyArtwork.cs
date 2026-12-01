using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Mirrorhold.E0
{
    // Both maps print the same survey grid, margins and coordinates on their own district extent.
    public sealed class DistrictSurveyArtwork : IDisposable
    {
        public const string EntranceColor = "#E7BA65";
        private readonly Font font;
        private readonly Material template;
        private readonly Material lettering;
        private readonly Dictionary<string, Material> inks = new Dictionary<string, Material>();

        public DistrictSurveyArtwork(Material template, Font font)
        {
            this.template = template;
            this.font = font;
            lettering = new Material(Resources.Load<Shader>("DistrictArt/SurveyLettering")) { name = "District map lettering" };
            SyncFontAtlas(font);
            Font.textureRebuilt += SyncFontAtlas;
        }

        private void SyncFontAtlas(Font rebuilt)
        {
            if (rebuilt == font) lettering.mainTexture = font.material.mainTexture;
        }

        public static void FitFoundation(Transform foundation, Plot plot, float unit)
        {
            foundation.localPosition = Vector3.down * .39f;
            foundation.localScale = new Vector3(plot.Definition.width * unit - .55f, .75f, plot.Definition.depth * unit - .55f);
        }

        public Material Tint(string hex)
        {
            if (!inks.TryGetValue(hex, out var material))
            {
                ColorUtility.TryParseHtmlString(hex, out var color);
                material = new Material(template) { name = hex, color = color };
                inks.Add(hex, material);
            }
            return material;
        }

        public static Transform Box(string name, Transform parent, Vector3 position, Vector3 size, Material material)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            var collider = box.GetComponent<Collider>();
            collider.enabled = false;
            Object.Destroy(collider);
            box.transform.SetParent(parent, false);
            box.transform.localPosition = position;
            box.transform.localScale = size;
            box.GetComponent<MeshRenderer>().sharedMaterial = material;
            return box.transform;
        }

        public TextMesh Label(string value, Transform parent, Vector3 localPosition, float size)
        {
            var label = new GameObject(value, typeof(TextMesh)).GetComponent<TextMesh>();
            label.transform.SetParent(parent, false);
            label.transform.localPosition = localPosition;
            label.transform.localRotation = Quaternion.Euler(90, 0, 0);
            label.font = font;
            label.anchor = TextAnchor.MiddleCenter;
            label.alignment = TextAlignment.Center;
            label.fontSize = 48;
            label.characterSize = size;
            label.color = Color.white;
            label.text = value;
            label.GetComponent<MeshRenderer>().sharedMaterial = lettering;
            return label;
        }

        public void Draw(Transform layer, RectInt bounds, float unit, bool underground)
        {
            float width = bounds.width * unit, depth = bounds.height * unit;
            Vector3 mid = new Vector3(bounds.center.x * unit, 0, bounds.center.y * unit);
            if (underground)
            {
                float trim = unit * .6f;
                Box("District base", layer, mid + Vector3.back * (trim * .5f) + Vector3.down * 1.3f,
                    new Vector3(width + 1, 2, depth + trim + 1), Tint("#57605D"));
                Box("Subsoil", layer, mid - Vector3.up * .15f,
                    new Vector3(width, .4f, depth), Tint("#485555"));
            }

            var ink = Tint(underground ? "#617070" : "#8C9189");
            string line = underground ? "Survey grid" : "Survey line";
            float y = underground ? .07f : .02f;
            float thickness = underground ? .05f : .065f;
            for (int x = bounds.xMin; x <= bounds.xMax; x++)
                Box(line, layer, new Vector3(x * unit, y, mid.z), new Vector3(.24f, thickness, depth), ink);
            for (int z = bounds.yMin; z <= bounds.yMax; z++)
                Box(line, layer, new Vector3(mid.x, y, z * unit), new Vector3(width, thickness, .24f), ink);

            var edge = new GameObject("Map coordinates").transform;
            edge.SetParent(layer, false);
            var margin = Tint("#444B50");
            float top = bounds.yMax * unit + 2f, left = bounds.xMin * unit - 2f;
            Box("Column margin", edge, new Vector3(mid.x, 0, top), new Vector3(width, .2f, 4), margin);
            Box("Row margin", edge, new Vector3(left, 0, mid.z), new Vector3(4, .2f, depth), margin);
            for (int x = bounds.xMin; x < bounds.xMax; x++)
                Label(((char)('A' + x - bounds.xMin)).ToString(), edge, new Vector3((x + .5f) * unit, .21f, top), .70f);
            for (int z = bounds.yMin; z < bounds.yMax; z++)
                Label((bounds.yMax - z).ToString(), edge, new Vector3(left, .21f, (z + .5f) * unit), .64f);
        }

        public static Transform Entrance(Plot plot, Transform parcel, float unit, Material gold)
        {
            var normal = plot.EntranceNormal;
            var inverse = Quaternion.Euler(0, -90f * plot.Turns, 0);
            var direction = inverse * new Vector3(normal.x, 0, normal.y);
            Vector2 offset = (Vector2)plot.EntranceCell + Vector2.one * .5f - plot.Bounds.center;
            var gate = new GameObject("Vehicle entrance").transform;
            gate.SetParent(parcel, false);
            gate.localPosition = inverse * new Vector3(offset.x, 0, offset.y) * unit +
                direction * (unit * .43f) + Vector3.up * .9f;
            gate.localRotation = Quaternion.LookRotation(direction);
            Box("Threshold", gate, Vector3.zero, new Vector3(3.6f,.28f,.9f), gold);
            Box("Direction", gate, Vector3.forward * .72f, new Vector3(1.1f,.3f,1.65f), gold);
            return gate;
        }

        public void Dispose()
        {
            Font.textureRebuilt -= SyncFontAtlas;
            Object.Destroy(lettering);
            foreach (var material in inks.Values) Object.Destroy(material);
            inks.Clear();
        }
    }
}
