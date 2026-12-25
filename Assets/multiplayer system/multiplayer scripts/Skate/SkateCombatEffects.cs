using UnityEngine;
using UnityEngine.Rendering;

namespace HitBoss.Multiplayer.Skate
{
    // Shared local presentation for host-approved combat events.
    public static class SkateCombatEffects
    {
        static Material particleMaterial;
        static Material smokeMaterial;
        static Material trailMaterial;
        static AudioClip pickupSound;
        static SkateVfxSettings vfx;

        public static void ConfigureVfx(SkateVfxSettings settings) => vfx = settings;

        static bool SpawnImported(SkateVfxSettings.Effect definition, Vector3 position)
        {
            if (definition == null || definition.prefab == null) return false;
            var effect = Object.Instantiate(definition.prefab, position, Quaternion.identity);
            effect.transform.localScale *= definition.scale;
            foreach (var particles in effect.GetComponentsInChildren<ParticleSystem>(true))
            {
                particles.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = particles.main;
                main.loop = false;
                main.stopAction = ParticleSystemStopAction.None;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                main.maxParticles = Mathf.Min(main.maxParticles, 128);
                if (particles.gameObject.activeInHierarchy) particles.Play(false);
            }
            foreach (var light in effect.GetComponentsInChildren<Light>(true)) light.enabled = false;
            Object.Destroy(effect, Mathf.Max(.1f, definition.lifetime));
            return true;
        }

        public static void SpawnPlayerImpact(Vector3 position, byte kind)
        {
            if (!AllowEffect(position, 55f)) return;
            var definition = vfx == null ? null : kind == 1 ? vfx.knockout : kind == 2 ? vfx.fall : vfx.hit;
            if (SpawnImported(definition, position)) return;
            var particles = CreateParticles(kind == 1 ? "Knockout impact" : kind == 2 ? "Fall impact" : "Hit impact", position,
                new Color(1f, .8f, .25f, 1), Color.clear, 8, 2f, .1f, .4f, .2f);
            RestartBurst(particles, 8);
        }

        public static void SpawnRecovery(Vector3 position)
        {
            if (AllowEffect(position, 45f)) SpawnImported(vfx != null ? vfx.recovery : null, position);
        }

        public static void ConfigureMaterials(Material particles, Material trails, AudioClip pickup=null)
        {
            if (particles != null) particleMaterial = particles;
            if (trails != null) trailMaterial = trails;
            pickupSound=pickup;
        }

        public static void SpawnPickupPop(Vector3 position)
        {
            if(!AllowEffect(position,45f))return;
            if(pickupSound!=null)AudioSource.PlayClipAtPoint(pickupSound,position,.28f);
            if(SpawnImported(vfx != null ? vfx.pickup : null, position)) return;
            var pop=CreateParticles("Mystery box pickup pop",position,new Color(.3f,.9f,1f,1f),new Color(.8f,.35f,1f,0),16,3.8f,.12f,.5f,.25f);
            var shape=pop.shape;shape.shapeType=ParticleSystemShapeType.Sphere;shape.radius=.4f;
            var main=pop.main;main.startColor=new ParticleSystem.MinMaxGradient(new Color(.3f,.9f,1f),new Color(1f,.8f,.18f));
            RestartBurst(pop,16);
            var ring=CreateParticles("Pickup sparkle ring",position,new Color(1f,.9f,.4f,1),Color.clear,12,2f,.07f,.32f,0);
            var ringShape=ring.shape;ringShape.shapeType=ParticleSystemShapeType.Circle;ringShape.radius=.5f;
            ring.transform.rotation=Quaternion.Euler(90,0,0);RestartBurst(ring,12);
        }

        static int budgetFrame, effectsThisFrame;
        static int viewFrame = -1;
        static Camera cachedView;
        internal static Camera ViewCamera()
        {
            if (viewFrame == Time.frameCount) return cachedView;
            viewFrame = Time.frameCount;
            cachedView = null;
            foreach(var player in SkateCombat.Players)
                if(player!=null && player.IsOwner && !player.Player.IsBot.Value) { cachedView=player.Player.playerCamera!=null?player.Player.playerCamera.GetComponent<Camera>():null; break; }
            if(cachedView==null)cachedView=Camera.main;
            return cachedView;
        }
        public static bool Nearby(Vector3 position,float distance=65f)
        {
            var camera = ViewCamera();
            return camera==null || (camera.transform.position-position).sqrMagnitude<distance*distance;
        }
        static bool AllowEffect(Vector3 position,float distance)
        {
            if (Unity.Netcode.NetworkManager.Singleton != null &&
                Unity.Netcode.NetworkManager.Singleton.IsServer && !Unity.Netcode.NetworkManager.Singleton.IsClient) return false;
            if(!Nearby(position,distance))return false;
            if(budgetFrame!=Time.frameCount){budgetFrame=Time.frameCount;effectsThisFrame=0;}
            return ++effectsThisFrame<=6;
        }
        public static void SpawnBoost(Transform skater, float seconds)
        {
            if(skater==null || !AllowEffect(skater.position,45f))return;
            var green = new Color(.62f, 1f, .15f, .95f);
            var gold = new Color(1f, .9f, .25f, 0f);
            if (!SpawnImported(vfx != null ? vfx.boost : null, skater.position - skater.forward * .45f))
            {
                var burst = CreateParticles("Boost flash", skater.position - skater.forward * .45f,
                    green, gold, 12, 6f, .1f, .5f, 0f);
                var shape = burst.shape;
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.angle = 24f;
                shape.radius = .35f;
                burst.transform.rotation = Quaternion.LookRotation(-skater.forward);
                RestartBurst(burst, 12);
            }

            for (int side = -1; side <= 1; side += 2)
            {
                var streak = new GameObject("Speed Boost Streak");
                var trail = streak.AddComponent<TrailRenderer>();
                ConfigureTrail(trail, .25f, .36f, green, gold);
                streak.AddComponent<SkateTemporaryTrail>().Configure(
                    skater, new Vector3(side * .38f, -.45f, -.55f), seconds, .4f);
            }
        }

        public static void SpawnSlide(Transform fighter)
        {
            if (fighter == null || !AllowEffect(fighter.position,40f)) return;
            Vector3 position = fighter.position + Vector3.up * .35f + fighter.forward * 1.15f;
            if (SpawnImported(vfx != null ? vfx.slide : null, position))
            {
                SpawnSlideTrail(fighter);
                return;
            }
            Color primary = new Color(.15f, .8f, 1f, .9f);
            Color secondary = new Color(.75f, 1f, 1f, .1f);

            ParticleSystem particles = CreateParticles(
                "Slide Spark",
                position,
                primary,
                secondary,
                13,
                2.8f,
                .13f,
                .34f,
                .08f);

            ParticleSystem.ShapeModule shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 16f;
            shape.radius = .12f;
            particles.transform.rotation = Quaternion.LookRotation(fighter.forward);
            RestartBurst(particles, 13);
            SpawnSlideTrail(fighter);
        }

        public static void SpawnExplosion(Vector3 position, bool mine)
        {
            if (!mine && SkateRoundSeries.Instance?.OnPodium != true)
            {
                foreach (var player in SkateCombat.Players)
                {
                    if (player == null || !player.IsSpawned || !player.IsOwner || player.Player.IsBot.Value) continue;
                    float distance = Vector3.Distance(player.Position, position);
                    if (distance < 22f)
                    {
                        float strength = 1f - Mathf.InverseLerp(3f, 22f, distance);
                        player.Player.playerCamera?.ShakeFromBlast(strength * strength);
                    }
                    break;
                }
            }
            if(!AllowEffect(position,70f))return;
            if (SpawnImported(vfx != null ? (mine ? vfx.mineBlast : vfx.bombBlast) : null, position + Vector3.up * .2f))
            {
                SpawnBlastSmoke(position, mine);
                return;
            }
            Color hot = mine
                ? new Color(1f, .28f, .04f, 1f)
                : new Color(1f, .65f, .08f, 1f);
            Color smokeColor = new Color(.22f, .15f, .12f, .05f);

            ParticleSystem burst = CreateParticles(
                mine ? "Mine Blast" : "Bomb Blast",
                position + Vector3.up * .2f,
                hot,
                smokeColor,
                mine ? 22 : 40,
                mine ? 8f : 13f,
                mine ? .25f : .52f,
                mine ? .85f : 1.25f,
                .22f);
            ParticleSystem.ShapeModule burstShape = burst.shape;
            burstShape.shapeType = ParticleSystemShapeType.Sphere;
            burstShape.radius = .22f;
            RestartBurst(burst, mine ? 22 : 40);

            ParticleSystem sparks = CreateParticles(
                "Blast Sparks",
                position + Vector3.up * .25f,
                new Color(1f, .95f, .5f, 1f),
                new Color(1f, .15f, .02f, 0f),
                mine ? 12 : 16,
                mine ? 10f : 12f,
                .045f,
                .55f,
                .55f);
            ParticleSystem.ShapeModule sparkShape = sparks.shape;
            sparkShape.shapeType = ParticleSystemShapeType.Sphere;
            sparkShape.radius = .08f;
            RestartBurst(sparks, mine ? 12 : 16);

            SpawnBlastSmoke(position, mine);
        }

        static void SpawnBlastSmoke(Vector3 position, bool mine)
        {
            int count = mine ? 14 : 25;
            ParticleSystem smoke = CreateParticles(
                "Blast Smoke",
                position + Vector3.up * .68f,
                new Color(.61f, .55f, .5f, .88f),
                new Color(.32f, .3f, .29f, 0f),
                count, mine ? 2.3f : 3.5f, mine ? 2.1f : 4.6f,
                mine ? 1.65f : 2.55f, -.1f);
            var main = smoke.main;
            main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            var size = smoke.sizeOverLifetime;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0, .3f, 1, 1.25f));
            var smokeTexture = vfx != null ? vfx.blastSmokeTexture : null;
            if (smokeTexture != null)
            {
                if (smokeMaterial == null)
                    smokeMaterial = new Material(Shader.Find("Sprites/Default"))
                        { name = "Blast smoke particles", hideFlags = HideFlags.HideAndDontSave };
                if (smokeMaterial.mainTexture != smokeTexture) smokeMaterial.mainTexture = smokeTexture;
                smoke.GetComponent<ParticleSystemRenderer>().sharedMaterial = smokeMaterial;
            }
            ParticleSystem.ShapeModule smokeShape = smoke.shape;
            smokeShape.shapeType = ParticleSystemShapeType.Sphere;
            smokeShape.radius = mine ? .4f : 1.1f;
            ParticleSystem.NoiseModule smokeNoise = smoke.noise;
            smokeNoise.enabled = true;
            smokeNoise.strength = .45f;
            smokeNoise.frequency = .35f;
            smokeNoise.scrollSpeed = .2f;
            RestartBurst(smoke, count);
        }

        internal static void SpawnPodiumConfetti(Vector3 position)
        {
            const int count = 38;
            var confetti = CreateParticles("Podium confetti", position, Color.white, Color.white,
                count, 7.5f, .19f, 2.5f, .42f);
            var main = confetti.main;
            var colors = new Gradient();
            colors.SetKeys(new[]
            {
                new GradientColorKey(new Color(1,.81f,.13f), 0),
                new GradientColorKey(new Color(1,.28f,.56f), .33f),
                new GradientColorKey(new Color(.15f,.9f,1), .66f),
                new GradientColorKey(new Color(.64f,.38f,1), 1)
            }, new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 1) });
            main.startColor = new ParticleSystem.MinMaxGradient(colors) { mode = ParticleSystemGradientMode.RandomColor };
            main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            var shape = confetti.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 40;
            shape.radius = .3f;
            confetti.transform.rotation = Quaternion.Euler(-90, 0, 0);
            var spin = confetti.rotationOverLifetime;
            spin.enabled = true;
            spin.z = new ParticleSystem.MinMaxCurve(-6f, 6f);
            RestartBurst(confetti, count);
        }

        public static void AttachGroundTrail(Transform player, ulong networkId, bool bot)
        {
            if (player == null || player.GetComponent<SkateGroundTrail>() != null) return;
            Color color = bot
                ? Color.HSVToRGB(Mathf.Repeat((float)(networkId % 17) / 17f + .05f, 1f), .72f, 1f)
                : new Color(.15f, .85f, 1f, 1f);
            player.gameObject.AddComponent<SkateGroundTrail>().Configure(player, color);
        }

        static void SpawnSlideTrail(Transform fighter)
        {
            var trailObject = new GameObject("Slide Trail");
            var trail = trailObject.AddComponent<TrailRenderer>();
            ConfigureTrail(
                trail,
                .38f,
                .48f,
                new Color(.12f, .82f, 1f, .85f),
                new Color(.3f, .9f, 1f, 0f));
            trailObject.AddComponent<SkateTemporaryTrail>().Configure(
                fighter,
                new Vector3(0f, .08f, -.45f),
                .32f,
                .58f);
        }

        static ParticleSystem CreateParticles(
            string name,
            Vector3 position,
            Color start,
            Color end,
            int count,
            float speed,
            float size,
            float lifetime,
            float gravity)
        {
            var root = new GameObject(name, typeof(ParticleSystem));
            root.transform.position = position;
            ParticleSystem particles = root.GetComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = particles.main;
            main.loop = false;
            main.playOnAwake = false;
            main.duration = .12f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * .65f, lifetime);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * .6f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(size * .65f, size);
            main.startColor = start;
            main.gravityModifier = gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = Mathf.Max(64, count + 8);

            ParticleSystem.EmissionModule emission = particles.emission;
            emission.enabled = false;

            ParticleSystem.ColorOverLifetimeModule colors = particles.colorOverLifetime;
            colors.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(start, 0f),
                    new GradientColorKey(end, 1f)
                },
                new[]
                {
                    new GradientAlphaKey(start.a, 0f),
                    new GradientAlphaKey(0f, 1f)
                });
            colors.color = gradient;

            ParticleSystem.SizeOverLifetimeModule sizes = particles.sizeOverLifetime;
            sizes.enabled = true;
            sizes.size = new ParticleSystem.MinMaxCurve(1f,
                new AnimationCurve(
                    new Keyframe(0f, .45f),
                    new Keyframe(.18f, 1f),
                    new Keyframe(1f, 0f)));

            ParticleSystemRenderer renderer = particles.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = EffectMaterial();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            Object.Destroy(root, lifetime + .5f);
            return particles;
        }

        static void RestartBurst(ParticleSystem particles, int count)
        {
            particles.Clear(true);
            particles.Emit(count);
            particles.Play(true);
        }

        internal static Material EffectMaterial()
        {
            if (particleMaterial != null) return particleMaterial;
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                ?? Shader.Find("Particles/Standard Unlit")
                ?? Shader.Find("Sprites/Default");
            particleMaterial = new Material(shader)
            {
                name = "Runtime Combat Effect",
                hideFlags = HideFlags.HideAndDontSave,
                renderQueue = 3000
            };
            return particleMaterial;
        }

        internal static void ConfigureTrail(
            TrailRenderer trail,
            float width,
            float time,
            Color start,
            Color end)
        {
            trail.sharedMaterial = TrailMaterial();
            trail.time = time;
            trail.minVertexDistance = .08f;
            trail.widthCurve = new AnimationCurve(
                new Keyframe(0f, width),
                new Keyframe(1f, width * .12f));
            var gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(start, 0f),
                    new GradientColorKey(end, 1f)
                },
                new[]
                {
                    new GradientAlphaKey(start.a, 0f),
                    new GradientAlphaKey(0f, 1f)
                });
            trail.colorGradient = gradient;
            trail.textureMode = LineTextureMode.Stretch;
            trail.alignment = LineAlignment.View;
            trail.numCornerVertices = 2;
            trail.numCapVertices = 2;
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.receiveShadows = false;
            trail.emitting = false;
        }

        static Material TrailMaterial()
        {
            if (trailMaterial != null) return trailMaterial;
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit")
                ?? Shader.Find("Sprites/Default");
            trailMaterial = new Material(shader)
            {
                name = "Runtime Skate Trail",
                hideFlags = HideFlags.HideAndDontSave,
                renderQueue = 3000
            };
            if (trailMaterial.HasProperty("_Surface")) trailMaterial.SetFloat("_Surface", 1f);
            if (trailMaterial.HasProperty("_Blend")) trailMaterial.SetFloat("_Blend", 0f);
            if (trailMaterial.HasProperty("_BaseColor")) trailMaterial.SetColor("_BaseColor", Color.white);
            return trailMaterial;
        }
    }

    public sealed class SkateGroundTrail : MonoBehaviour
    {
        Transform target;
        TrailRenderer[] trails;
        Vector3 lastPosition;
        bool ready;
        Color normalColor;
        bool nearby = true;
        float nextVisibilityCheck;
        float nextGroundSample;
        Vector3 groundPoint, groundNormal;
        bool hasGround, drawTrail;
        readonly RaycastHit[] groundHits = new RaycastHit[16];

        public void Configure(Transform value, Color color)
        {
            target = value;
            normalColor = color;
            lastPosition = target.position;
            trails = new TrailRenderer[2];
            for (int i = 0; i < trails.Length; i++)
            {
                var trailObject = new GameObject(i == 0 ? "Left Ground Trail" : "Right Ground Trail");
                trails[i] = trailObject.AddComponent<TrailRenderer>();
                SkateCombatEffects.ConfigureTrail(
                    trails[i],
                    .085f,
                    .8f,
                    new Color(color.r, color.g, color.b, .35f),
                    new Color(color.r, color.g, color.b, 0f));
                trails[i].emitting = false;
            }
            ready = true;
        }

        public void SetBoosting(bool boosting)
        {
            Color color = boosting ? new Color(.7f, 1f, .13f) : normalColor;
            foreach (TrailRenderer trail in trails)
            {
                trail.startColor = new Color(color.r, color.g, color.b, boosting ? .65f : .35f);
                trail.endColor = new Color(color.r, color.g, color.b, 0f);
                trail.widthMultiplier = boosting ? 1.5f : 1f;
            }
        }

        void LateUpdate()
        {
            if (!ready || target == null || trails == null) return;
            Vector3 position = target.position;
            float movement = (position - lastPosition).sqrMagnitude;
            lastPosition = position;
            var series = SkateRoundSeries.Instance;
            if (series != null && series.IsSurvival) { StopEmitting(); return; }
            float now = Time.time;
            if (now >= nextVisibilityCheck)
            {
                nearby = SkateCombatEffects.Nearby(position, 45f);
                nextVisibilityCheck = now + .2f;
            }
            if (movement > 9f)
            {
                StopEmitting();
                nextGroundSample = 0;
                foreach (var trail in trails) if (trail != null) trail.Clear();
                return;
            }
            float frameMinimum = .55f * Time.deltaTime;
            if (!nearby || movement <= frameMinimum * frameMinimum) { StopEmitting(); return; }
            Vector3 behind = position - target.forward * .38f;
            if (now >= nextGroundSample)
            {
                // Both skates use the same nearby surface plane. Trace once and follow it between samples.
                nextGroundSample = now + .04f;
                SampleGround(behind + Vector3.up * 1.75f);
            }
            if (!hasGround) { StopEmitting(); return; }
            drawTrail = true;

            for (int i = 0; i < trails.Length; i++)
            {
                if (trails[i] == null) continue;
                float side = i == 0 ? -.18f : .18f;
                Vector3 wanted = behind + target.right * side;
                wanted.y -= Vector3.Dot(wanted - groundPoint, groundNormal) / groundNormal.y;
                trails[i].transform.position = wanted + groundNormal * .035f;
                if (!trails[i].emitting) trails[i].emitting = true;
            }
        }

        void SampleGround(Vector3 origin)
        {
            hasGround = false;
            float closest = float.PositiveInfinity;
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, groundHits, 4f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = groundHits[i];
                if (hit.normal.y < .4f || hit.distance >= closest ||
                    hit.collider.GetComponentInParent<NetworkPlayer>() != null ||
                    hit.collider.GetComponentInParent<SkateNetworkItem>() != null) continue;
                closest = hit.distance;
                groundNormal = hit.normal;
                groundPoint = hit.point;
                hasGround = true;
            }
        }

        void StopEmitting()
        {
            if (!drawTrail) return;
            drawTrail = false;
            foreach (TrailRenderer trail in trails)
                if (trail != null) trail.emitting = false;
        }

        void OnDisable() => StopEmitting();

        void OnDestroy()
        {
            if (trails == null) return;
            foreach (TrailRenderer trail in trails)
                if (trail != null) Destroy(trail.gameObject);
        }
    }

    public sealed class SkateTemporaryTrail : MonoBehaviour
    {
        Transform target;
        Vector3 localOffset;
        float followUntil;
        float destroyAt;
        TrailRenderer trail;

        public void Configure(Transform value, Vector3 offset, float followFor, float fadeFor)
        {
            target = value;
            localOffset = offset;
            followUntil = Time.time + followFor;
            destroyAt = followUntil + fadeFor;
            trail = GetComponent<TrailRenderer>();
            if (trail != null) trail.emitting = true;
            Follow();
        }

        void LateUpdate()
        {
            if (Time.time < followUntil && target != null)
            {
                Follow();
                return;
            }
            if (trail != null) trail.emitting = false;
            if (Time.time >= destroyAt) Destroy(gameObject);
        }

        void Follow()
        {
            transform.position = target.TransformPoint(localOffset);
        }
    }
}
