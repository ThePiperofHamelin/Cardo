using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Mirrorhold.E0
{
    // Split the approved road mesh along a jagged seam. Its kerbs and lane markings keep their
    // imported materials, and the perimeter stays at grade where the neighbouring tiles meet it.
    internal sealed class E0StreetRupture
    {
        private struct Vertex
        {
            public Vector3 position;
            public Vector2 uv;
            public Vertex(Vector3 p, Vector2 t) { position = p; uv = t; }
            public static Vertex Between(Vertex a, Vertex b, float t) =>
                new Vertex(Vector3.Lerp(a.position, b.position, t), Vector2.Lerp(a.uv, b.uv, t));
        }

        // Normalized cell coordinates, south edge to north edge.
        private static readonly Vector2[] Seam = {
            new Vector2(-.12f,-.5f), new Vector2(.08f,-.26f), new Vector2(-.07f,-.04f),
            new Vector2(.10f,.17f), new Vector2(-.03f,.33f), new Vector2(.12f,.5f)
        };
        private readonly MeshRenderer intactRoad, intactPipe;
        private readonly Transform road, pipe;
        private readonly Mesh mesh;
        private readonly Vector3[] intact, deformed;
        private readonly List<Vector3> offsets = new List<Vector3>();
        private readonly Transform[] pipeEnds = new Transform[2];
        private readonly LineRenderer[] leaks = new LineRenderer[2];
        private readonly float unit;
        private float previousCrack = -1f, previousSink = -1f, previousPipe = -1f;

        public E0StreetRupture(Transform module, Transform main, float cellSize, Material water)
        {
            unit = cellSize;
            intactRoad = module.GetComponent<MeshRenderer>();
            intactPipe = main.GetComponent<MeshRenderer>();
            road = Child("Fractured carriageway", module.parent);
            mesh = Cut(module.GetComponent<MeshFilter>(), road, out intact);
            deformed = new Vector3[intact.Length];
            road.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            road.gameObject.AddComponent<MeshRenderer>().sharedMaterials = intactRoad.sharedMaterials;
            intactRoad.enabled = false;

            // P01's straight barrel lies on its local X axis. Keep both outer couplings fixed.
            pipe = Child("Failed water main", main.parent);
            pipe.localPosition = main.localPosition;
            pipe.localRotation = main.localRotation;
            for (int i = 0; i < pipeEnds.Length; i++)
            {
                int sign = i == 0 ? -1 : 1;
                var end = pipeEnds[i] = Child("Pipe end", pipe);
                end.localPosition = Vector3.right * (sign * unit * .5f);
                var barrel = Child("Barrel", end);
                barrel.localPosition = Vector3.left * (sign * unit * .25f);
                barrel.localScale = Vector3.Scale(main.localScale, new Vector3(.5f, 1, 1));
                barrel.gameObject.AddComponent<MeshFilter>().sharedMesh = main.GetComponent<MeshFilter>().sharedMesh;
                barrel.gameObject.AddComponent<MeshRenderer>().sharedMaterials = intactPipe.sharedMaterials;
                var leak = leaks[i] = Child("Escaping water",pipe).gameObject.AddComponent<LineRenderer>();
                leak.useWorldSpace = false;
                leak.sharedMaterial = water;
                leak.positionCount = 9;
                leak.numCapVertices = 3;
                leak.startWidth = .025f*unit;
                leak.endWidth = .008f*unit;
            }
            intactPipe.enabled = false;
        }

        private static Transform Child(string name, Transform parent)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        // Clip an already convex polygon to one half-plane in the road's XZ plane.
        private static List<Vertex> Clip(List<Vertex> input, Vector2 normal, float distance)
        {
            var output = new List<Vertex>(input.Count + 1);
            if (input.Count == 0) return output;
            Vertex a = input[input.Count - 1];
            float Side(Vertex v) => normal.x*v.position.x + normal.y*v.position.z - distance;
            float da = Side(a);
            foreach (var b in input)
            {
                float db = Side(b);
                if ((da >= 0) != (db >= 0)) output.Add(Vertex.Between(a,b,da/(da-db)));
                if (db >= 0) output.Add(b);
                a = b; da = db;
            }
            return output;
        }

        private Mesh Cut(MeshFilter source, Transform frame, out Vector3[] positions)
        {
            var input = source.sharedMesh;
            var sourcePositions = input.vertices;
            var tex = input.uv;
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var submeshes = new List<int>[input.subMeshCount];
            Matrix4x4 matrix = frame.worldToLocalMatrix * source.transform.localToWorldMatrix;
            var points = new Vertex[sourcePositions.Length];
            for (int i=0; i<points.Length; i++)
                points[i] = new Vertex(matrix.MultiplyPoint3x4(sourcePositions[i]), tex.Length == points.Length ? tex[i] : Vector2.zero);

            // Intersect every material layer with the same triangular facets. A painted stripe,
            // a kerb and the asphalt under it must interpolate exactly the same displacement.
            static float Cross(Vector2 v, Vector2 w) => v.x*w.y - v.y*w.x;
            void Emit(List<Vertex> triangle, List<int> faces, Vector2 a, Vector2 b, Vector2 c,
                float wa, float wb, float wc, int side)
            {
                float area = Cross(b-a,c-a);
                float winding = Mathf.Sign(area);
                List<Vertex> Inside(List<Vertex> input, Vector2 start, Vector2 end)
                {
                    Vector2 edge = end-start;
                    var normal = new Vector2(-edge.y,edge.x)*winding;
                    return Clip(input,normal,Vector2.Dot(normal,start));
                }
                var piece = Inside(Inside(Inside(triangle,a,b),b,c),c,a);
                if (piece.Count < 3) return;
                int first = vertices.Count;
                foreach (var v in piece)
                {
                    var fromA = new Vector2(v.position.x,v.position.z)-a;
                    float u = Cross(fromA,c-a)/area;
                    float w = Cross(b-a,fromA)/area;
                    float weight = Mathf.Clamp01(wa*(1-u-w)+wb*u+wc*w);
                    offsets.Add(new Vector3(side*.065f, side>0 ? -.20f : -.13f, 0)*unit*weight);
                    vertices.Add(v.position);
                    uvs.Add(v.uv);
                }
                for (int k=2; k<piece.Count; k++)
                {
                    faces.Add(first); faces.Add(first+k-1); faces.Add(first+k);
                }
            }

            for (int sub=0; sub<input.subMeshCount; sub++)
            {
                var faces = submeshes[sub] = new List<int>();
                var indices = input.GetTriangles(sub);
                for (int i=0; i<indices.Length; i+=3)
                {
                    var triangle = new List<Vertex> { points[indices[i]], points[indices[i+1]], points[indices[i+2]] };
                    for (int j=1; j<Seam.Length; j++)
                    {
                        Vector2 start = Seam[j-1]*unit, end = Seam[j]*unit;
                        float startDrop = j==1 ? 0f : 1f;
                        float endDrop = j==Seam.Length-1 ? 0f : 1f;
                        for (int side=-1; side<=1; side+=2)
                        {
                            var outsideStart = new Vector2(side*unit*.5f,start.y);
                            var outsideEnd = new Vector2(side*unit*.5f,end.y);
                            Emit(triangle,faces,outsideStart,start,end,0,startDrop,endDrop,side);
                            Emit(triangle,faces,outsideStart,end,outsideEnd,0,endDrop,0,side);
                        }
                    }
                }
            }
            positions = vertices.ToArray();
            var result = new Mesh { name="Road fracture", subMeshCount=submeshes.Length };
            result.SetVertices(vertices);
            result.SetUVs(0,uvs);
            for (int i=0; i<submeshes.Length; i++) result.SetTriangles(submeshes[i],i);
            result.RecalculateNormals(); result.RecalculateBounds();
            return result;
        }

        public void Animate(float crack, float sink, float pipeDrop)
        {
            if (previousSink != sink || previousCrack != crack)
            {
                for (int i=0; i<intact.Length; i++)
                {
                    Vector3 v = offsets[i];
                    deformed[i] = intact[i] + new Vector3(v.x * crack, v.y * sink, 0);
                }
                mesh.vertices = deformed;
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                previousSink = sink;
                previousCrack = crack;
            }
            if (previousPipe == pipeDrop) return;
            for (int i=0; i<pipeEnds.Length; i++)
            {
                var end = pipeEnds[i];
                end.localRotation = Quaternion.Euler(0,0,(i==0 ? -13f : 8f)*pipeDrop);
                end.localScale = new Vector3(1-.30f*pipeDrop,1,1);
                int side = i==0 ? -1 : 1;
                Vector3 lip = pipe.InverseTransformPoint(end.TransformPoint(new Vector3(-side*unit*.5f, .08f*unit,0)));
                var leak = leaks[i];
                leak.enabled = pipeDrop>.15f;
                for (int j=0; j<leak.positionCount; j++)
                {
                    float u = j/(float)(leak.positionCount-1);
                    var spray = new Vector3(-side*.17f*u, .25f*u*(1-u), side*.18f*u)*unit;
                    var point = lip + spray*pipeDrop;
                    point.y = Mathf.Lerp(point.y,-pipe.localPosition.y+.15f,u*u*pipeDrop);
                    leak.SetPosition(j,point);
                }
            }
            previousPipe = pipeDrop;
        }

        public void Release()
        {
            intactRoad.enabled = true;
            intactPipe.enabled = true;
            road.gameObject.SetActive(false);
            pipe.gameObject.SetActive(false);
            Object.Destroy(road.gameObject);
            Object.Destroy(pipe.gameObject);
            ReleaseMesh();
        }

        public void ReleaseMesh() => Object.Destroy(mesh);
    }
}
