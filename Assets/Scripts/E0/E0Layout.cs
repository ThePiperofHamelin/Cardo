using System;
using UnityEngine;

namespace Mirrorhold.E0
{
    [Serializable]
    public struct Parcel
    {
        public int x, z, width, depth;
        public RectInt Bounds => new RectInt(x, z, width, depth);
    }

    [Serializable]
    public struct Site
    {
        public int x, z;
        public Vector2Int Cell => new Vector2Int(x, z);
    }

    [Serializable]
    public struct SurfaceHazard
    {
        // Local grid units from the unrotated plot's southwest corner.
        public float x, z, width, depth;
        public bool hatched;
    }

    [Serializable]
    public sealed class PlotDefinition
    {
        public string id, label, use, entrance;
        public int x, z, width, depth, gateOffset, turns;
        public bool movable, rotatable, reinforced;
        public SurfaceHazard[] hazards;
    }

    [Serializable]
    public sealed class E0Layout
    {
        public int width, depth;
        public string warehouse, market, exchangePlot, designatedHome, garage;
        public RewindSites rewind;
        public Parcel[] mainRoads, sideRoads, waterway;
        public Site drain, bypassAccess, roadFailure;
        public Site[] oldChannel, collector, bypass;
        public Site[] damage, sightline, throughRoute, turningRoute;
        public PlotDefinition[] buildings;
        public static E0Layout Read(TextAsset asset)
        {
            if (asset == null)
                throw new ArgumentNullException(nameof(asset));
            return JsonUtility.FromJson<E0Layout>(asset.text);
        }
    }
}
