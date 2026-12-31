using System.Linq;
using Unity.Netcode;
using UnityEngine;

namespace HitBoss.Multiplayer.Skate
{
    public enum SkateWeapon { None = 0, Bomb = 1, Mine = 2, Spikes = 3, Fireball = 4, Shield = 5 }
    public enum SkateItemKind { MysteryBox = 1, Bomb = 3, Mine = 4, Spikes = 5, Fireball = 6 }
    public sealed class SkateNetworkItem : NetworkBehaviour
    {
        public SkateItemKind kind;
        public int damage = 3;
        public float radius = 3, force = 8, lift = 1.5f, downTime = 2.5f;
        public GameObject explosionEffect;
        public GameObject visualPrefab;
        [Min(1f)] public float trapLifetime = 20f;
        public static readonly System.Collections.Generic.List<SkateNetworkItem> ActiveItems = new System.Collections.Generic.List<SkateNetworkItem>();
        MysteryBoxReward reward;
        SkateMatchRules pickupSource; int pickupSlot = -1;
        double nextScan;
        public bool ArmedTrap => (kind == SkateItemKind.Mine || kind == SkateItemKind.Spikes) && IsSpawned && NetworkManager.ServerTime.Time - born >= .75;
        public void SetPickupSource(SkateMatchRules source, int slot) { pickupSource = source; pickupSlot = slot; }
        public bool IsPickup => kind == SkateItemKind.MysteryBox;
        BoxCollider spikesArea;
        readonly System.Collections.Generic.Dictionary<ulong, Vector3> lastPositions = new System.Collections.Generic.Dictionary<ulong, Vector3>();
        SkateCombat attacker;
        double born, explodeAt = double.MaxValue;
        bool consumed;
        Vector3 previousProjectilePosition;
        public void SetAttacker(SkateCombat value) => attacker = value;
        public void SetReward(MysteryBoxReward value) => reward = value;
        public override void OnNetworkSpawn()
        {
            born = NetworkManager.ServerTime.Time;
            previousProjectilePosition = transform.position;
            spikesArea = GetComponent<BoxCollider>();
            lastPositions.Clear();
            ActiveItems.Add(this);
            EnsureVisualPrefab();
            if (IsPickup)
                (GetComponent<SkatePickupPresentation>() ?? gameObject.AddComponent<SkatePickupPresentation>()).Configure();
            var body = GetComponent<Rigidbody>();
            if (body != null)
            {
                body.isKinematic = !IsServer || (kind != SkateItemKind.Bomb && kind != SkateItemKind.Fireball);
                if (kind == SkateItemKind.Fireball) body.useGravity = false;
            }
            foreach (var col in GetComponentsInChildren<Collider>())
            {
                col.enabled = IsServer;
                if (IsPickup || kind == SkateItemKind.Mine || kind == SkateItemKind.Spikes) col.isTrigger = true;
                if (attacker != null) foreach (var own in attacker.GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(col, own);
            }
        }
        public override void OnNetworkDespawn() { ActiveItems.Remove(this); lastPositions.Clear(); }
        public static SkateCombat NearestEligible(Vector3 position, MysteryBoxReward prize, float reach)
        {
            SkateCombat nearest = null; float best = reach * reach;
            foreach (var player in SkateCombat.Players)
            {
                if (player == null || !player.IsSpawned || !player.CanCollect(prize)) continue;
                float distance = (player.Position - position).sqrMagnitude;
                if (distance > best || distance == best && nearest != null && player.NetworkObjectId >= nearest.NetworkObjectId) continue;
                nearest = player; best = distance;
            }
            return nearest;
        }
        void EnsureVisualPrefab()
        {
            if (visualPrefab == null || transform.Find("Mine Visual") != null) return;
            var visual = Instantiate(visualPrefab, transform, false);
            visual.name = "Mine Visual";
            visual.transform.localPosition = new Vector3(0, .15f, 0);
            visual.transform.localRotation = Quaternion.identity;
            visual.transform.localScale = Vector3.one;
            foreach (var behaviour in visual.GetComponentsInChildren<MonoBehaviour>(true))
                behaviour.enabled = false;
            foreach (var collider in visual.GetComponentsInChildren<Collider>(true))
                collider.enabled = false;
            foreach (var body in visual.GetComponentsInChildren<Rigidbody>(true))
            {
                body.isKinematic = true;
                body.detectCollisions = false;
            }
        }
        void Update()
        {
            if (!IsSpawned || !IsServer || consumed) return;
            double age = NetworkManager.ServerTime.Time - born;
            if (!(MatchConnection.Instance?.ActiveRules is SkateMatchRules rules) || !rules.Running) return;
            if (kind == SkateItemKind.Spikes) return; // Fast trap contacts are swept in FixedUpdate.
            if (kind == SkateItemKind.Bomb || kind == SkateItemKind.Fireball)
            {
                if (age >= 4 || NetworkManager.ServerTime.Time >= explodeAt) Explode();
                return;
            }
            if (NetworkManager.ServerTime.Time < nextScan) return;
            nextScan = NetworkManager.ServerTime.Time + .06;
            if (IsPickup)
            {
                var player = NearestEligible(transform.position, reward, 2f);
                if (player != null && player.CollectOnServer(reward))
                {
                    consumed = true;
                    EffectRpc(transform.position+Vector3.up*.9f);
                    pickupSource?.PickupCollected(pickupSlot, this); NetworkObject.Despawn();
                }
                return;
            }
            if (age < .75) return;
            foreach (var player in SkateCombat.Players)
                if (player != null && player != attacker && player.CanAct && (player.Position - transform.position).sqrMagnitude <= 1.5625f)
                { Explode(); return; }
            if (age > 15) { consumed = true; NetworkObject.Despawn(); }
        }

        void FixedUpdate()
        {
            if (kind == SkateItemKind.Fireball && IsSpawned && IsServer && !consumed)
            {
                Vector3 delta = transform.position - previousProjectilePosition;
                if (delta.sqrMagnitude > .0001f)
                {
                    float nearest = delta.magnitude;
                    bool hitSomething = false;
                    foreach (var hit in Physics.SphereCastAll(previousProjectilePosition, .22f, delta.normalized,
                        delta.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    {
                        if (hit.collider.GetComponentInParent<SkateNetworkItem>() != null ||
                            (attacker != null && hit.collider.GetComponentInParent<NetworkPlayer>() == attacker.Player)) continue;
                        if (hit.distance <= nearest) { nearest = hit.distance; hitSomething = true; }
                    }
                    if (hitSomething) { transform.position = previousProjectilePosition + delta.normalized * nearest; Explode(); return; }
                }
                previousProjectilePosition = transform.position;
                return;
            }
            if (kind != SkateItemKind.Spikes || !IsSpawned || !IsServer || consumed || spikesArea == null) return;
            if (!(MatchConnection.Instance?.ActiveRules is SkateMatchRules rules) || !rules.Running) return;
            if (NetworkManager.ServerTime.Time - born > trapLifetime) { consumed = true; NetworkObject.Despawn(); return; }
            var area = new Bounds(spikesArea.center, spikesArea.size);
            area.Expand(new Vector3(.7f, 1f, .7f));
            foreach (var player in SkateCombat.Players)
            {
                if (player == null || !player.IsSpawned) continue;
                Vector3 point = transform.InverseTransformPoint(player.Position + Vector3.up * .5f);
                bool hadPrevious = lastPositions.TryGetValue(player.NetworkObjectId, out var previous);
                lastPositions[player.NetworkObjectId] = point;
                if (!ArmedTrap || player == attacker || !player.CanAct || player.IsProtected) continue;
                bool hit = area.Contains(point);
                Vector3 delta = point - previous;
                // Sweep across the strip so a fast skater cannot skip it between physics steps.
                if (!hit && hadPrevious && delta.sqrMagnitude > .0001f && delta.sqrMagnitude < 100f)
                    hit = area.IntersectRay(new Ray(previous, delta.normalized), out var distance) && distance <= delta.magnitude;
                if (hit) player.DamageOnServer(Mathf.Max(damage, player.MaxHealth), attacker, transform.position, force, lift, downTime);
            }
        }

        void OnCollisionEnter(Collision collision)
        {
            if (IsServer && kind == SkateItemKind.Fireball &&
                (attacker == null || collision.collider.GetComponentInParent<NetworkPlayer>() != attacker.Player))
                Explode();
            else if (IsServer && kind == SkateItemKind.Bomb && explodeAt == double.MaxValue && collision.collider.GetComponentInParent<SkateCombat>() != attacker)
                explodeAt = NetworkManager.ServerTime.Time + .1;
        }
        void Explode()
        {
            if (consumed) return;
            consumed = true;
            float blastRadius = kind == SkateItemKind.Bomb ? radius * 1.5f : radius;
            foreach (var player in SkateCombat.Players.ToArray())
                if (player != null && player != attacker && Vector3.Distance(player.Position, transform.position) <= blastRadius && SkateCombat.ClearPath(transform.position, player.Position))
                    player.DamageOnServer(damage, attacker, transform.position, force, lift, downTime);
            EffectRpc(transform.position); NetworkObject.Despawn();
        }
        [Rpc(SendTo.Everyone)]
        void EffectRpc(Vector3 position)
        {
            if(IsPickup){SkateCombatEffects.SpawnPickupPop(position);return;}
            if (kind == SkateItemKind.Fireball) SkateCombatEffects.SpawnPlayerImpact(position, 1);
            else SkateCombatEffects.SpawnExplosion(position, kind == SkateItemKind.Mine);
            if (explosionEffect != null) Destroy(Instantiate(explosionEffect, position, Quaternion.identity), 4);
        }
    }
}
