using UnityEngine;

namespace HitBoss.Multiplayer.Skate
{
    public static class SkateWeaponAim
    {
        public static Vector3 Resolve(SkateCombat owner, out SkateCombat target)
        {
            var view = owner.Player.playerCamera;
            Vector3 origin = view != null ? view.transform.position : owner.Position + Vector3.up;
            Vector3 forward = view != null ? view.transform.forward : owner.Player.movement.transform.forward;
            Vector3 point = origin + forward * 65f;
            float nearestWall = 65f;
            foreach (var hit in Physics.RaycastAll(origin, forward, 65f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.GetComponentInParent<NetworkPlayer>() != null ||
                    hit.collider.GetComponentInParent<SkateNetworkItem>() != null) continue;
                if (hit.distance < nearestWall) { nearestWall = hit.distance; point = hit.point; }
            }
            target = null;
            float best = Mathf.Cos(7f * Mathf.Deg2Rad);
            foreach (var player in SkateCombat.Players)
            {
                if (player == null || player == owner || !player.IsSpawned || !player.CanAct) continue;
                Vector3 center = player.Position + Vector3.up * .65f;
                Vector3 delta = center - origin;
                if (delta.sqrMagnitude > 65f * 65f || delta.sqrMagnitude < 1f) continue;
                float alignment = Vector3.Dot(forward, delta.normalized);
                if (alignment <= best || !SkateCombat.ClearPath(origin, center)) continue;
                best = alignment; target = player;
            }
            if (target != null)
            {
                point = target.Position + Vector3.up * .65f;
                float speed = owner.Item.Value == (int)SkateWeapon.Fireball ? 45f : 32f;
                float lead = Mathf.Min(.55f, Vector3.Distance(owner.Position, point) / speed);
                point += Vector3.ClampMagnitude(target.ThrowMomentum, 45f) * lead;
            }
            Vector3 launch = owner.Position + Vector3.up * .65f;
            Vector3 direction = point - launch;
            return direction.sqrMagnitude > .01f ? direction.normalized : forward;
        }

        public static void FireballLaunch(SkateCombat owner, Vector3 aim, out Vector3 position, out Vector3 velocity)
        {
            if (float.IsNaN(aim.sqrMagnitude) || float.IsInfinity(aim.sqrMagnitude) || aim.sqrMagnitude < .01f)
                aim = owner.Player.movement.transform.forward;
            aim.Normalize();
            Vector3 hand = owner.Position + Vector3.up * .65f;
            float clearance = .9f;
            foreach (var hit in Physics.SphereCastAll(hand, .22f, aim, clearance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (hit.collider.GetComponentInParent<NetworkPlayer>() == null &&
                    hit.collider.GetComponentInParent<SkateNetworkItem>() == null)
                    clearance = Mathf.Min(clearance, Mathf.Max(.05f, hit.distance - .03f));
            position = hand + aim * clearance;
            velocity = aim * 45f + Vector3.ClampMagnitude(owner.ThrowMomentum, 50f) * .65f;
        }
    }
}
