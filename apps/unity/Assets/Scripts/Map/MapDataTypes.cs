using System;
using UnityEngine;

namespace TenTides.Map
{
    [Serializable]
    public class Vec2XZ
    {
        public float x;
        public float z;
    }

    [Serializable]
    public class Vec3Json
    {
        public float x;
        public float y;
        public float z;

        public Vector3 ToVector3() => new Vector3(x, y, z);
    }

    [Serializable]
    public class HeightmapMeta
    {
        public string file;
        public int resolution;
        public float spacing;
    }

    [Serializable]
    public class UnityMeta
    {
        public Vec3Json terrainPosition;
        public Vec3Json terrainSize;
        public int heightmapResolution;
    }

    [Serializable]
    public class SeedDependentMeta
    {
        public bool terrain;
        public bool boxes;
        public bool sites;
        public bool flags;
        public bool bases;
        public bool emplacements;
        public bool loot;
        public bool supplies;
        public bool trees;
        public bool tallGrass;
        public bool clutter;
        public bool mines;
    }

    [Serializable]
    public class MapMeta
    {
        public string format;
        public int version;
        public string mapId;
        public string mapName;
        public int seed;
        public string biome;
        public Vec2XZ size;
        public float half;
        public Vec2XZ origin;
        public HeightmapMeta heightmap;
        public float minHeight;
        public float maxHeight;
        public float quantStep;
        public float seaLevel;
        public UnityMeta unity;
        public SeedDependentMeta seedDependent;
    }

    [Serializable]
    public class SitePlacement
    {
        public float x;
        public float z;
        public float rx;
        public float rz;
        public float rot;
        public string ground;
    }

    [Serializable]
    public class BoxPlacement
    {
        public float x;
        public float y;
        public float z;
        public float w;
        public float h;
        public float d;
        public float rot;
        public float pitch;
        public float roll;
        public string mat;
        public string tint;
        public bool solid;
        public int building;
        public string part;
        public bool deck;
        public string prop;
    }

    [Serializable]
    public class FlagPlacement
    {
        public string id;
        public string name;
        public float x;
        public float y;
        public float z;
        public float r;
    }

    [Serializable]
    public class BasePlacement
    {
        public float x;
        public float y;
        public float z;
        public float face;
    }

    [Serializable]
    public class BasesPlacement
    {
        public BasePlacement blue;
        public BasePlacement red;
    }

    [Serializable]
    public class TreePlacement
    {
        public string id;
        public string kind;
        public float x;
        public float y;
        public float z;
        public float height;
        public float lean;
    }

    [Serializable]
    public class GrassPlacement
    {
        public float x;
        public float z;
        public float radius;
    }

    [Serializable]
    public class ClutterPlacement
    {
        public string prop;
        public float x;
        public float y;
        public float z;
        public float yaw;
        public float tilt;
        public float scale;
    }

    [Serializable]
    public class PointPlacement
    {
        public float x;
        public float y;
        public float z;
    }

    [Serializable]
    public class MapPlacements
    {
        public string mapId;
        public int seed;
        public BoxPlacement[] boxes;
        public SitePlacement[] sites;
        public FlagPlacement[] flags;
        public BasesPlacement bases;
        public TreePlacement[] trees;
        public GrassPlacement[] tallGrass;
        public ClutterPlacement[] clutter;
        public PointPlacement[] loot;
        public PointPlacement[] supplies;
    }
}
