using System.Collections.Generic;
using HitBoss.Multiplayer.Skate;
using UnityEngine;

namespace HitBoss.Multiplayer
{
    internal sealed class BattleBotAI
    {
        sealed class Plan
        {
            public SkateCombat Enemy;
            public SkateNetworkItem Pickup;
            public Vector3 Target;
            public float Pace;
            public double RefreshAt, RetreatUntil;
        }

        readonly Dictionary<SkateCombat, Plan> plans = new Dictionary<SkateCombat, Plan>();

        public void Clear() => plans.Clear();

        public void Target(SkateCombat bot, IReadOnlyList<SkateCombat> players, RoundArena arena,
            double now, out Vector3 target, out float pace)
        {
            if (!plans.TryGetValue(bot, out var plan))
            {
                plan = new Plan();
                plans.Add(bot, plan);
            }
            if (now < plan.RefreshAt && (plan.Pickup == null || plan.Pickup.IsSpawned))
            {
                target = plan.Target;
                pace = plan.Pace;
                return;
            }
            plan.RefreshAt = now + .19 + bot.NetworkObjectId % 7 * .027;
            Vector3 origin = bot.Position;
            float side = bot.NetworkObjectId % 2 == 0 ? 1 : -1;
            SkateCombat threat = null, enemy = null;
            float nearest = float.PositiveInfinity, best = float.PositiveInfinity;
            foreach (var other in players)
            {
                if (other == bot || !other.CanAct) continue;
                float distance = Flat(other.Position - origin).magnitude;
                if (distance < nearest) { threat = other; nearest = distance; }
                if (other.IsProtected) continue;
                int pursuers = 0;
                foreach (var entry in plans)
                    if (entry.Key != bot && entry.Key != null && entry.Key.CanAct &&
                        entry.Value.Enemy == other && entry.Value.Pickup == null && entry.Value.RetreatUntil <= now)
                        pursuers++;
                float cost = distance + pursuers * 13f + Mathf.Abs(other.Position.y - origin.y) * 3f;
                if (other == plan.Enemy) cost -= 7f;
                if (cost < best) { best = cost; enemy = other; }
            }
            plan.Enemy = enemy;

            bool attacked = false;
            if (threat != null && nearest < 8f) attacked = bot.TryBotAttack(threat);
            if (!attacked && enemy != null && (enemy != threat || nearest >= 8f) &&
                (enemy.Position - origin).sqrMagnitude < 1600f) attacked = bot.TryBotAttack(enemy);
            if (attacked || nearest < 3.1f)
                plan.RetreatUntil = now + (attacked ? bot.SlideSpeed > 0 ? 1.05 : .78 : .65);

            bool holdingSlide = bot.SlideSpeed > 0;
            var pickup = !holdingSlide && now >= plan.RetreatUntil && bot.ItemCount.Value == 0 && nearest > 5f
                ? FindPickup(bot, plan.Pickup) : null;
            plan.Pickup = pickup;
            float cruise = bot.Player.movement.skateForwardSpeed;
            pace = cruise;
            if (holdingSlide)
            {
                // Finish the slide in the direction the skater committed to, then move away.
                target = origin + bot.Player.movement.transform.forward * 12;
            }
            else if (threat != null && now < plan.RetreatUntil)
            {
                var away = Flat(origin - threat.Position);
                if (away.sqrMagnitude < .01f) away = bot.Player.movement.transform.right * side;
                target = origin + Quaternion.Euler(0, side * 38, 0) * away.normalized * 13;
                pace = cruise * 1.1f;
            }
            else if (pickup != null)
            {
                target = pickup.transform.position;
                pace = cruise * 1.04f;
            }
            else if (enemy != null)
            {
                Vector3 towards = Flat(enemy.Position - origin);
                float distance = towards.magnitude;
                Vector3 lane = Vector3.Cross(Vector3.up, towards.normalized) * side;
                float range = bot.Item.Value == (int)SkateWeapon.Fireball ? 17f :
                    bot.Item.Value == (int)SkateWeapon.Bomb ? 10f : 4.3f;
                Vector3 lead = Vector3.ClampMagnitude(Flat(enemy.ThrowMomentum) * .28f, 6f);
                if (distance > range + 3)
                    target = enemy.Position + lead - towards.normalized * range + lane * Mathf.Min(5f, distance * .18f);
                else if (distance < range - .7f || now < bot.AttackReadyAt.Value)
                {
                    target = origin + (lane - towards.normalized * .5f) * 9f;
                    pace = cruise * .84f;
                }
                else
                {
                    target = enemy.Position + lead * .45f - towards.normalized * (range - 1.4f);
                    pace = cruise * .8f;
                }
            }
            else
            {
                float angle = Mathf.Repeat((float)now * .14f + bot.NetworkObjectId * .67f, 2 * Mathf.PI);
                target = arena.transform.position + new Vector3(Mathf.Sin(angle) * arena.halfSize.x * .46f, 0,
                    Mathf.Cos(angle) * arena.halfSize.y * .46f);
            }

            plan.Target = target = arena.KeepInside(target, 5f);
            plan.Pace = pace;
        }

        SkateNetworkItem FindPickup(SkateCombat bot, SkateNetworkItem previous)
        {
            float best = float.PositiveInfinity;
            SkateNetworkItem selected = null;
            foreach (var pickup in SkateNetworkItem.ActiveItems)
            {
                if (pickup == null || !pickup.IsSpawned || !pickup.IsPickup) continue;
                var offset = pickup.transform.position - bot.Position;
                int claims = 0;
                foreach (var entry in plans)
                    if (entry.Key != bot && entry.Key != null && entry.Key.CanAct && entry.Value.Pickup == pickup) claims++;
                float score = offset.magnitude + claims * 26f + Mathf.Abs(offset.y) * 5f;
                if (pickup == previous) score -= 9f;
                if (score >= best) continue;
                best = score;
                selected = pickup;
            }
            return selected;
        }

        static Vector3 Flat(Vector3 position) => new Vector3(position.x, 0, position.z);
    }
}
