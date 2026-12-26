using System.Collections.Generic;
using HitBoss.Multiplayer.Skate;
using UnityEngine;
using UnityEngine.Rendering;

namespace HitBoss.Multiplayer
{
    internal sealed class RoundTrails
    {
        const float Lifetime = 6f;
        const float Width = .48f;
        const float OwnGrace = .45f;
        const float CellSize = 4f;
        const float MinStepSquared = .09f;
        const float SparkDistanceSquared = 58f * 58f;
        internal struct Hit { public SkateCombat Victim; public ulong Owner; public Vector3 Origin; }
        sealed class Segment
        {
            public Vector3 start, end;
            public ulong player;
            public double born;
            public int query;
        }
        sealed class TrailVisual
        {
            public TrailRibbon Ribbon;
            public ParticleSystem Sparks;
            public Color Tint;
            public Vector3 TravelDirection;
            public int Frame;
            public double StartedAt, LastMoved, ReuseAt;
            public bool SparkEmission;
        }

        readonly Queue<Segment> segments = new Queue<Segment>();
        readonly Stack<Segment> segmentPool = new Stack<Segment>();
        readonly Dictionary<Vector2Int, List<Segment>> cells = new Dictionary<Vector2Int, List<Segment>>();
        readonly Stack<List<Segment>> cellPool = new Stack<List<Segment>>();
        readonly Dictionary<ulong, Vector3> pathEnds = new Dictionary<ulong, Vector3>();
        readonly Dictionary<ulong, TrailVisual> visuals = new Dictionary<ulong, TrailVisual>();
        readonly Queue<TrailVisual> fadingVisuals = new Queue<TrailVisual>();
        readonly Stack<TrailVisual> visualPool = new Stack<TrailVisual>();
        readonly List<ulong> staleVisuals = new List<ulong>();
        Material ribbonMaterial;
        int query;

        public void Sample(IReadOnlyList<SkateCombat> players, double now, List<Hit> hits)
        {
            while (segments.Count > 0 && now - segments.Peek().born >= Lifetime) Remove(segments.Dequeue());
            hits.Clear();
            foreach (var player in players)
            {
                ulong id = player.NetworkObjectId;
                if (!CanEmit(player)) { pathEnds.Remove(id); continue; }
                var point = player.Position - Vector3.up * .35f;
                if (!pathEnds.TryGetValue(id, out var before)) continue;
                float distance = (point - before).sqrMagnitude;
                if (distance < MinStepSquared || distance >= 100f) continue;
                if (TryHit(before, point, id, now, out var segment))
                    hits.Add(new Hit { Victim = player, Owner = segment.player, Origin = segment.end });
            }
            // Publish all paths after testing the same snapshot. Iteration order cannot decide a hit.
            foreach (var player in players)
            {
                if (!CanEmit(player)) continue;
                var id = player.NetworkObjectId;
                var point = player.Position - Vector3.up * .35f;
                if (pathEnds.TryGetValue(id, out var previous))
                {
                    float delta = (point - previous).sqrMagnitude;
                    if (delta < MinStepSquared) continue;
                    if (delta < 100f) Add(previous, point, id, now);
                }
                pathEnds[id] = point;
            }
        }

        public bool Danger(Vector3 start, Vector3 end, ulong owner, double now)
            => TryHit(start, end, owner, now, out _);

        static bool CanEmit(SkateCombat player) => player.IsSpawned && !player.Downed.Value &&
            !player.HasFinishedRace && !player.IsProtected;

        // Index the collision width as well as the line so a sweep in a neighboring cell can hit it.
        void Add(Vector3 start, Vector3 end, ulong owner, double now)
        {
            var segment = segmentPool.Count > 0 ? segmentPool.Pop() : new Segment();
            segment.start = start;
            segment.end = end;
            segment.player = owner;
            segment.born = now;
            segment.query = 0;
            segments.Enqueue(segment);
            CellBounds(start, end, Width, out var min, out var max);
            for (int x = min.x; x <= max.x; x++)
                for (int z = min.y; z <= max.y; z++)
                {
                    var key = new Vector2Int(x, z);
                    if (!cells.TryGetValue(key, out var bucket))
                    {
                        bucket = cellPool.Count > 0 ? cellPool.Pop() : new List<Segment>(16);
                        cells.Add(key, bucket);
                    }
                    bucket.Add(segment);
                }
        }

        void Remove(Segment segment)
        {
            CellBounds(segment.start, segment.end, Width, out var min, out var max);
            for (int x = min.x; x <= max.x; x++)
                for (int z = min.y; z <= max.y; z++)
                {
                    var key = new Vector2Int(x, z);
                    var bucket = cells[key];
                    int index = bucket.IndexOf(segment);
                    int last = bucket.Count - 1;
                    bucket[index] = bucket[last];
                    bucket.RemoveAt(last);
                    if (bucket.Count != 0) continue;
                    cells.Remove(key);
                    cellPool.Push(bucket);
                }
            segmentPool.Push(segment);
        }

        static void CellBounds(Vector3 a, Vector3 b, float margin, out Vector2Int min, out Vector2Int max)
        {
            min = new Vector2Int(Mathf.FloorToInt((Mathf.Min(a.x, b.x) - margin) / CellSize),
                Mathf.FloorToInt((Mathf.Min(a.z, b.z) - margin) / CellSize));
            max = new Vector2Int(Mathf.FloorToInt((Mathf.Max(a.x, b.x) + margin) / CellSize),
                Mathf.FloorToInt((Mathf.Max(a.z, b.z) + margin) / CellSize));
        }

        bool TryHit(Vector3 start, Vector3 end, ulong owner, double now, out Segment contact)
        {
            contact = null;
            float nearest = float.PositiveInfinity;
            int stamp = ++query;
            var from = Flat(start);
            var to = Flat(end);
            float low = Mathf.Min(start.y, end.y) - .9f, high = Mathf.Max(start.y, end.y) + .9f;
            CellBounds(start, end, 0, out var min, out var max);
            for (int x = min.x; x <= max.x; x++)
                for (int z = min.y; z <= max.y; z++)
                {
                    if (!cells.TryGetValue(new Vector2Int(x, z), out var bucket)) continue;
                    foreach (var segment in bucket)
                    {
                        if (segment.query == stamp) continue;
                        segment.query = stamp;
                        double age = now - segment.born;
                        if (age >= Lifetime || (segment.player == owner && age < OwnGrace)) continue;
                        if (low > Mathf.Max(segment.start.y, segment.end.y) || high < Mathf.Min(segment.start.y, segment.end.y)) continue;
                        var a = Flat(segment.start);
                        var b = Flat(segment.end);
                        float distance = PointDistance(from, a, b);
                        if (distance >= nearest || !Intersects(from, to, a, b)) continue;
                        nearest = distance;
                        contact = segment;
                    }
                }
            return contact != null;
        }

        static Vector2 Flat(Vector3 p) => new Vector2(p.x, p.z);
        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
        static float PointDistance(Vector2 p, Vector2 a, Vector2 b)
        {
            var along = b - a;
            return (p - a - along * Mathf.Clamp01(Vector2.Dot(p - a, along) / Mathf.Max(.0001f, along.sqrMagnitude))).sqrMagnitude;
        }
        static bool Intersects(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            var ab = b - a;
            var cd = d - c;
            float determinant = Cross(ab, cd);
            if (Mathf.Abs(determinant) > .0001f)
            {
                float t = Cross(c - a, cd) / determinant;
                float u = Cross(c - a, ab) / determinant;
                if (t >= 0 && t <= 1 && u >= 0 && u <= 1) return true;
            }
            return Mathf.Min(Mathf.Min(PointDistance(a, c, d), PointDistance(b, c, d)),
                Mathf.Min(PointDistance(c, a, b), PointDistance(d, a, b))) < Width * Width;
        }

        public void Draw(IReadOnlyList<SkateCombat> players, Transform root, Material material, Vector3 viewpoint, double now)
        {
            while (fadingVisuals.Count > 0 && fadingVisuals.Peek().ReuseAt <= now)
            {
                var old = fadingVisuals.Dequeue();
                old.Ribbon.Clear();
                old.Sparks.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                old.Ribbon.Transform.gameObject.SetActive(false);
                visualPool.Push(old);
            }
            foreach (var fading in fadingVisuals)
                fading.Ribbon.Refresh(fading.Tint, now, (fading.Ribbon.Position - viewpoint).sqrMagnitude < SparkDistanceSquared);
            int frame = Time.frameCount;
            foreach (var player in players)
            {
                if (player == null || !CanEmit(player)) continue;
                ulong id = player.NetworkObjectId;
                Vector3 position = player.Position - Vector3.up * .35f;
                var appearance = player.Player != null ? player.Player.appearance : null;
                Color tint = appearance != null ? appearance.BodyTint : Color.white;
                tint.a = 1;
                if (visuals.TryGetValue(id, out var visual) &&
                    (visual.Ribbon.Position - position).sqrMagnitude > 36f)
                {
                    Retire(id, now);
                    visual = null;
                }
                if (visual == null)
                {
                    visual = GetVisual(root, material, tint, position, now);
                    visuals[id] = visual;
                }
                else if (visual.Tint != tint) ApplyTint(visual, tint);
                visual.Frame = frame;
                Vector3 movement = position - visual.Ribbon.Position;
                float viewDistance = (position - viewpoint).sqrMagnitude;
                if (movement.sqrMagnitude > .0004f)
                {
                    visual.LastMoved = now;
                    visual.TravelDirection = movement.normalized;
                }
                visual.Ribbon.Move(position, tint, now, viewDistance < SparkDistanceSquared);
                bool emit = now - visual.StartedAt >= .12 && now - visual.LastMoved < .16 && viewDistance < SparkDistanceSquared;
                if (visual.SparkEmission != emit) SetSparkEmission(visual, emit);
                if (emit)
                    visual.Sparks.transform.position = position - visual.TravelDirection * 3.2f + Vector3.up * .55f;
            }
            staleVisuals.Clear();
            foreach (var entry in visuals)
                if (entry.Value.Frame != frame) staleVisuals.Add(entry.Key);
            foreach (ulong id in staleVisuals) Retire(id, now);
        }

        TrailVisual GetVisual(Transform root, Material material, Color tint, Vector3 position, double now)
        {
            TrailVisual visual;
            if (visualPool.Count > 0) visual = visualPool.Pop();
            else
            {
                if (ribbonMaterial == null)
                {
                    ribbonMaterial = new Material(material != null ? material : SkateCombatEffects.EffectMaterial())
                        { name = "Double-sided Survival Trail", hideFlags = HideFlags.DontSave };
                    ribbonMaterial.SetFloat("_Cull", (float)CullMode.Off);
                }
                var ribbon = new TrailRibbon(root, ribbonMaterial, Lifetime);
                visual = new TrailVisual { Ribbon = ribbon, Sparks = CreateSparks(ribbon.Transform) };
            }
            visual.Ribbon.Reset(position, now);
            visual.StartedAt = now;
            visual.LastMoved = double.NegativeInfinity;
            visual.Sparks.transform.position = position;
            ApplyTint(visual, tint);
            visual.Sparks.Play(false);
            return visual;
        }

        static void ApplyTint(TrailVisual visual, Color tint)
        {
            visual.Tint = tint;
            var main = visual.Sparks.main;
            main.startColor = new ParticleSystem.MinMaxGradient(tint, Color.Lerp(tint, Color.white, .32f));
        }

        static ParticleSystem CreateSparks(Transform parent)
        {
            var item = new GameObject("Trail sparks");
            item.transform.SetParent(parent, false);
            var sparks = item.AddComponent<ParticleSystem>();
            sparks.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = sparks.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.42f, .8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(.85f, 2.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(.135f, .28f);
            main.gravityModifier = -.19f;
            main.maxParticles = 24;
            var shape = sparks.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = .43f;
            var emission = sparks.emission;
            emission.enabled = false;
            emission.rateOverTime = 23;
            var fade = sparks.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(.9f, 0), new GradientAlphaKey(.65f, .45f), new GradientAlphaKey(0, 1) });
            fade.color = gradient;
            var renderer = sparks.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = SkateCombatEffects.EffectMaterial();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            return sparks;
        }

        static void SetSparkEmission(TrailVisual visual, bool active)
        {
            visual.SparkEmission = active;
            var emission = visual.Sparks.emission;
            emission.enabled = active;
        }

        void Retire(ulong id, double now)
        {
            var visual = visuals[id];
            visuals.Remove(id);
            SetSparkEmission(visual, false);
            visual.Sparks.Stop(false, ParticleSystemStopBehavior.StopEmitting);
            visual.ReuseAt = now + Lifetime;
            fadingVisuals.Enqueue(visual);
        }

        public void StopDrawing(double now)
        {
            staleVisuals.Clear();
            staleVisuals.AddRange(visuals.Keys);
            foreach (ulong id in staleVisuals) Retire(id, now);
        }

        public void Clear()
        {
            foreach (var visual in visuals.Values) visual.Ribbon.Destroy();
            foreach (var visual in fadingVisuals) visual.Ribbon.Destroy();
            foreach (var visual in visualPool) visual.Ribbon.Destroy();
            if (ribbonMaterial != null) Object.Destroy(ribbonMaterial);
            ribbonMaterial = null;
            visuals.Clear();
            fadingVisuals.Clear();
            visualPool.Clear();
            while (segments.Count > 0) Remove(segments.Dequeue());
            pathEnds.Clear();
        }
    }
}
