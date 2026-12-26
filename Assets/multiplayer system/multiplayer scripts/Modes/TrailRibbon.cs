using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace HitBoss.Multiplayer
{
    internal sealed class TrailRibbon
    {
        const int MaxPoints = 192;
        const float FullHeight = 1.25f;
        const float TaperLength = 4.4f;
        const float BottomOffset = .54f;

        struct Point
        {
            public Vector3 Position;
            public double Born;
            public float Distance;
        }

        readonly Queue<Point> path = new Queue<Point>(MaxPoints);
        readonly List<Vector3> vertices = new List<Vector3>((MaxPoints + 1) * 2);
        readonly List<Vector2> uv = new List<Vector2>((MaxPoints + 1) * 2);
        readonly List<Color32> colors = new List<Color32>((MaxPoints + 1) * 2);
        readonly List<int> triangles = new List<int>(MaxPoints * 6);
        readonly Mesh mesh;
        readonly float lifetime;
        Point last, head;
        double began, nextMesh;

        public Transform Transform { get; }
        public Vector3 Position { get; private set; }

        public TrailRibbon(Transform parent, Material material, float lifetime)
        {
            this.lifetime = lifetime;
            var item = new GameObject("Survival trail", typeof(MeshFilter), typeof(MeshRenderer));
            Transform = item.transform;
            Transform.SetParent(parent, false);
            var renderer = item.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            mesh = new Mesh { name = "Flat Survival Trail" };
            mesh.MarkDynamic();
            item.GetComponent<MeshFilter>().sharedMesh = mesh;
        }

        public void Reset(Vector3 position, double now)
        {
            Clear();
            Position = position;
            began = now;
            nextMesh = 0;
            last = head = new Point { Position = Transform.InverseTransformPoint(position), Born = now };
            path.Enqueue(last);
            Transform.gameObject.SetActive(true);
        }

        public void Move(Vector3 position, Color tint, double now, bool nearby)
        {
            if ((position - Position).sqrMagnitude > .0001f)
            {
                Position = position;
                Vector3 point = Transform.InverseTransformPoint(position);
                float step = Vector3.Distance(last.Position, point);
                head = new Point { Position = point, Born = now, Distance = last.Distance + step };
                if (step >= (nearby ? .65f : 1.3f))
                {
                    if (path.Count >= MaxPoints) path.Dequeue();
                    path.Enqueue(head);
                    last = head;
                }
            }
            Refresh(tint, now, nearby);
        }

        public void Refresh(Color tint, double now, bool nearby)
        {
            if (now < nextMesh) return;
            nextMesh = now + (nearby ? .033 : .07);
            while (path.Count > 0 && now - path.Peek().Born >= lifetime) path.Dequeue();
            vertices.Clear();
            uv.Clear();
            colors.Clear();
            triangles.Clear();
            float growth = Mathf.SmoothStep(0, 1, (float)((now - began) / .42));
            foreach (var point in path) Append(point, tint, now, growth);
            if (head.Distance > last.Distance + .01f && now - head.Born < lifetime)
                Append(head, tint, now, growth);
            mesh.Clear();
            if (vertices.Count < 4) return;
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
        }

        void Append(Point point, Color tint, double now, float growth)
        {
            int index = vertices.Count;
            float behind = Mathf.Max(0, head.Distance - point.Distance);
            float taper = Mathf.SmoothStep(0, 1, behind / TaperLength);
            float age = (float)((now - point.Born) / lifetime);
            float opacity = (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.75f, 1f, age))) * growth;
            float height = Mathf.Lerp(.035f, FullHeight, taper) * growth;
            Vector3 bottom = point.Position - Vector3.up * BottomOffset;
            vertices.Add(bottom);
            vertices.Add(bottom + Vector3.up * height);
            uv.Add(new Vector2(0, 0));
            uv.Add(new Vector2(0, 1));
            tint.a = opacity * Mathf.Lerp(.16f, .87f, taper);
            colors.Add(tint);
            tint.a *= .86f;
            colors.Add(tint);
            if (index == 0) return;
            triangles.Add(index - 2); triangles.Add(index - 1); triangles.Add(index);
            triangles.Add(index); triangles.Add(index - 1); triangles.Add(index + 1);
        }

        public void Clear()
        {
            path.Clear();
            mesh.Clear();
        }

        public void Destroy()
        {
            Object.Destroy(mesh);
            if (Transform != null) Object.Destroy(Transform.gameObject);
        }
    }
}
