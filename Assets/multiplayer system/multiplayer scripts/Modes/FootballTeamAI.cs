using System.Collections.Generic;
using HitBoss.Multiplayer.Skate;
using UnityEngine;

namespace HitBoss.Multiplayer
{
    // The host assigns one pursuer per team and keeps the other bots in a formation.
    internal sealed class FootballTeamAI
    {
        enum Role { Press, Keeper, Defender, Support }
        struct Assignment { public Role Role; public Vector3 Target; }

        readonly Dictionary<SkateCombat, Assignment> assignments = new Dictionary<SkateCombat, Assignment>();
        readonly List<SkateCombat> teamBots = new List<SkateCombat>(10);
        readonly SkateCombat[] pressers = new SkateCombat[2];
        SkateCombat receiver, lastTouch;
        double planAgain, passExpires, lastTouchAt;

        public void Reset()
        {
            assignments.Clear();
            pressers[0] = pressers[1] = null;
            receiver = lastTouch = null;
            planAgain = 0;
        }

        public void Plan(IReadOnlyList<SkateCombat> players, RoundArena arena, Vector3 ball, Vector3 velocity, double now)
        {
            if (now < planAgain) return;
            planAgain = now + .2;
            if (now >= passExpires || !Available(receiver)) receiver = null;
            assignments.Clear();
            Vector3 intercept = ClampToPitch(ball + Vector3.ClampMagnitude(Flat(velocity) * .35f, 6), arena);
            for (int team = 0; team < 2; team++)
                PlanTeam(players, arena, ball, velocity, intercept, team, now);
        }

        void PlanTeam(IReadOnlyList<SkateCombat> players, RoundArena arena, Vector3 ball, Vector3 velocity,
            Vector3 intercept, int team, double now)
        {
            Vector3 ownGoal = Goal(arena, team);
            Vector3 axis = Flat(Goal(arena, 1 - team) - ownGoal).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, axis);
            Vector3 center = arena.ballStart.position;
            float ballDepth = Vector3.Dot(ball - center, axis);
            float ballLane = Vector3.Dot(ball - center, right);
            teamBots.Clear();
            float humanReach = float.PositiveInfinity;
            SkateCombat nearest = null;
            float bestReach = float.PositiveInfinity;
            foreach (var player in players)
            {
                if (!Available(player) || player.RoundTeam.Value != team) continue;
                if (!player.Player.IsBot.Value)
                {
                    humanReach = Mathf.Min(humanReach, Flat(player.Position - intercept).magnitude);
                    continue;
                }
                teamBots.Add(player);
                float reach = Flat(player.Position - intercept).magnitude;
                if (player == pressers[team]) reach -= 1.65f;
                if (player == receiver) reach -= 12f;
                if (reach >= bestReach) continue;
                bestReach = reach;
                nearest = player;
            }
            // Give a nearby human room to play the ball. A pass recipient can still meet a moving pass.
            bool humanOnBall = humanReach < 3.8f && humanReach < bestReach + 1f;
            var presser = humanOnBall && nearest != receiver ? null : nearest;
            pressers[team] = presser;
            bool attacking = humanOnBall || Available(lastTouch) && lastTouch.RoundTeam.Value == team && now - lastTouchAt < 2.2;
            if (!attacking && ballDepth > 9f && bestReach < 8f) attacking = true;

            SkateCombat keeper = null;
            float closestGoal = float.PositiveInfinity;
            foreach (var bot in teamBots)
            {
                if (bot == presser) continue;
                float distance = Flat(bot.Position - ownGoal).sqrMagnitude;
                if (distance >= closestGoal) continue;
                closestGoal = distance;
                keeper = bot;
            }
            // Keep at least one field outlet when a human has a lone bot teammate.
            if (teamBots.Count <= 1 && humanOnBall) keeper = null;

            int fieldSlot = 0;
            int defenders = Mathf.Clamp((teamBots.Count - 2) / 2, 0, 3);
            foreach (var bot in teamBots)
            {
                if (bot == presser)
                {
                    float side = Vector3.Dot(bot.Position - intercept, right) < 0 ? -1 : 1;
                    float front = Vector3.Dot(bot.Position - intercept, axis);
                    Vector3 target = front > -.65f
                        ? intercept - axis * 2.8f + right * (front > .8f ? side * 3.1f : 0)
                        : intercept + axis * 1.35f;
                    if (bot == receiver || ballDepth < -20f) target = intercept;
                    Assign(bot, Role.Press, target, arena);
                }
                else if (bot == keeper)
                {
                    float keeperLane = Mathf.Clamp(Vector3.Dot(intercept - ownGoal, right) * .55f, -4.75f, 4.75f);
                    float keeperDepth = ballDepth < -14 ? 3.6f : 2.5f;
                    if (Vector3.Dot(velocity, axis) < -7 && ballDepth < -17) keeperDepth = 4.5f;
                    Assign(bot, Role.Keeper, ownGoal + axis * keeperDepth + right * keeperLane, arena);
                }
                else
                {
                    int slot = fieldSlot++;
                    if (slot < defenders)
                    {
                        float lane = (slot - (defenders - 1) * .5f) * 9.5f;
                        float depth = Mathf.Clamp(ballDepth - (attacking ? 18 : 12), -24, -5);
                        Assign(bot, Role.Defender, center + axis * depth + right * (lane + Mathf.Clamp(ballLane * .18f, -4, 4)), arena);
                    }
                    else
                    {
                        int wide = slot - defenders;
                        float side = wide % 2 == 0 ? -1 : 1;
                        float lane = side * (wide < 2 ? 13 : 6);
                        float depth = Mathf.Clamp(ballDepth + (attacking ? 8 : -4) - (wide / 2) * 8, -19, 24);
                        Assign(bot, Role.Support, center + axis * depth + right * lane, arena);
                    }
                }
            }
        }

        void Assign(SkateCombat bot, Role role, Vector3 target, RoundArena arena)
            => assignments[bot] = new Assignment { Role = role, Target = ClampToPitch(target, arena) };

        public bool TryTarget(SkateCombat bot, out Vector3 target, out float speed)
        {
            target = default;
            speed = 0;
            if (!assignments.TryGetValue(bot, out var plan)) return false;
            target = plan.Target;
            speed = plan.Role == Role.Press ? 17 : plan.Role == Role.Keeper ? 10 : 13;
            return true;
        }

        public bool CanKick(SkateCombat bot)
            => assignments.TryGetValue(bot, out var plan) &&
                (plan.Role == Role.Press || plan.Role == Role.Keeper || bot == receiver);

        public Vector3 Kick(SkateCombat bot, Vector3 ball, IReadOnlyList<SkateCombat> players, RoundArena arena, double now)
        {
            int team = bot.RoundTeam.Value;
            Vector3 goal = Goal(arena, 1 - team);
            Vector3 axis = Flat(goal - Goal(arena, team)).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, axis);
            Vector3 leftShot = goal - right * 3, rightShot = goal + right * 3;
            float leftRoom = LaneClearance(ball, leftShot, players, team), rightRoom = LaneClearance(ball, rightShot, players, team);
            Vector3 shot = leftRoom >= rightRoom ? leftShot : rightShot;
            float shotDistance = Flat(shot - ball).magnitude;
            Vector3 shotDirection = Flat(shot - ball).normalized;
            if (shotDistance < 23 && Vector3.Dot(shotDirection, axis) > .45f && Mathf.Max(leftRoom, rightRoom) > 1.8f)
                return shotDirection * Mathf.Lerp(18, 27, shotDistance / 23) + Vector3.up * .75f;

            SkateCombat partner = null;
            Vector3 pass = default;
            float best = 0;
            foreach (var player in players)
            {
                if (player == bot || !Available(player) || player.RoundTeam.Value != team) continue;
                var lead = ClampToPitch(player.Position + Vector3.ClampMagnitude(Flat(player.ThrowMomentum) * .23f, 4), arena);
                var delta = Flat(lead - ball);
                float length = delta.magnitude;
                if (length < 5 || length > 29) continue;
                float advance = Vector3.Dot(delta, axis);
                if (advance < -7 || (advance < 0 && shotDistance > 26)) continue;
                float clear = LaneClearance(ball, lead, players, team);
                if (clear < 2.1f) continue;
                float score = advance * .25f + Mathf.Abs(Vector3.Dot(delta, right)) * .12f +
                    Mathf.Min(6, clear) - length * .12f;
                if (score <= best) continue;
                best = score;
                partner = player;
                pass = delta;
            }
            if (partner != null)
            {
                receiver = partner.Player.IsBot.Value ? partner : null;
                passExpires = now + 1.5;
                return pass.normalized * Mathf.Clamp(10 + pass.magnitude * .55f, 13, 25) + Vector3.up * .25f;
            }

            // Keep the ball close while advancing, or clear to a flank when pinned near our goal.
            float lane = Vector3.Dot(ball - arena.ballStart.position, right);
            Vector3 left = axis - right * .65f, rightDribble = axis + right * .65f;
            float spaceLeft = LaneClearance(ball, ball + left * 7, players, team) - (lane < -17 ? 7 : 0);
            float spaceRight = LaneClearance(ball, ball + rightDribble * 7, players, team) - (lane > 17 ? 7 : 0);
            Vector3 dribble = spaceLeft > spaceRight ? left : rightDribble;
            float speed = Vector3.Dot(ball - arena.ballStart.position, axis) < -22 ? 17 : 8.5f;
            return dribble.normalized * speed + Vector3.up * .22f;
        }

        public void RegisterTouch(SkateCombat player, double now)
        {
            lastTouch = player;
            lastTouchAt = now;
            if (receiver == player || receiver != null && receiver.RoundTeam.Value != player.RoundTeam.Value) receiver = null;
            planAgain = 0;
        }

        static float LaneClearance(Vector3 from, Vector3 to, IReadOnlyList<SkateCombat> players, int team)
        {
            Vector3 along = Flat(to - from);
            float lengthSquared = Mathf.Max(.01f, along.sqrMagnitude), nearest = 64;
            foreach (var opponent in players)
            {
                if (!Available(opponent) || opponent.RoundTeam.Value == team) continue;
                var delta = Flat(opponent.Position - from);
                float t = Mathf.Clamp01(Vector3.Dot(delta, along) / lengthSquared);
                nearest = Mathf.Min(nearest, (delta - along * t).sqrMagnitude);
            }
            return Mathf.Sqrt(nearest);
        }

        static Vector3 Goal(RoundArena arena, int defendingTeam)
            => (defendingTeam == 0 ? arena.blueGoal : arena.orangeGoal).transform.position;
        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0, v.z);
        static bool Available(SkateCombat player) => player != null && player.IsSpawned && player.CanAct;
        static Vector3 ClampToPitch(Vector3 position, RoundArena arena)
        {
            var bounds = arena.PlayArea;
            position.x = Mathf.Clamp(position.x, bounds.min.x + 2, bounds.max.x - 2);
            position.z = Mathf.Clamp(position.z, bounds.min.z + 2, bounds.max.z - 2);
            return position;
        }
    }
}
