using System.Collections.Generic;
using HitBoss.Multiplayer.Skate;
using UnityEngine;

namespace HitBoss.Multiplayer
{
    // The host assigns one pursuer per team and keeps the other bots in a formation.
    internal sealed class FootballTeamAI
    {
        enum Role { Press, Keeper, Defender, Support }
        struct Assignment { public Role Role; public Vector3 Target; public float Pace; }

        readonly Dictionary<SkateCombat, Assignment> assignments = new Dictionary<SkateCombat, Assignment>();
        readonly List<SkateCombat> teamBots = new List<SkateCombat>(10);
        readonly HashSet<SkateCombat> marked = new HashSet<SkateCombat>();
        readonly SkateCombat[] pressers = new SkateCombat[2];
        readonly SkateCombat[] keepers = new SkateCombat[2];
        SkateCombat receiver, lastTouch;
        double planAgain, passExpires, lastTouchAt;

        public void Reset()
        {
            assignments.Clear();
            pressers[0] = pressers[1] = null;
            keepers[0] = keepers[1] = null;
            receiver = lastTouch = null;
            planAgain = 0;
        }

        public void Plan(IReadOnlyList<SkateCombat> players, RoundArena arena, Vector3 ball, Vector3 velocity, double now)
        {
            if (now < planAgain) return;
            planAgain = now + .18;
            if (now >= passExpires || !Available(receiver)) receiver = null;
            assignments.Clear();
            Vector3 intercept = arena.KeepInside(ball + Vector3.ClampMagnitude(Flat(velocity) * .48f, 13f));
            for (int team = 0; team < 2; team++)
                PlanTeam(players, arena, ball, velocity, intercept, team, now);
        }

        void PlanTeam(IReadOnlyList<SkateCombat> players, RoundArena arena, Vector3 ball, Vector3 velocity,
            Vector3 intercept, int team, double now)
        {
            Vector3 ownGoal = Goal(arena, team);
            Vector3 field = Flat(Goal(arena, 1 - team) - ownGoal);
            float halfLength = field.magnitude * .5f;
            Vector3 axis = field.normalized;
            Vector3 right = Vector3.Cross(Vector3.up, axis);
            float halfWidth = PitchWidth(arena, right);
            Vector3 center = arena.ballStart.position;
            float ballDepth = Vector3.Dot(ball - center, axis);
            float ballLane = Vector3.Dot(ball - center, right);
            teamBots.Clear();
            marked.Clear();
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
                Vector3 delta = Flat(intercept - player.Position);
                float reach = delta.magnitude - Mathf.Clamp(Vector3.Dot(player.ThrowMomentum, delta.normalized) * .28f, -4f, 5f);
                if (player == pressers[team]) reach -= 5f;
                if (player == keepers[team] && ballDepth > -halfLength + 21f) reach += 45f;
                if (player == receiver) reach -= 23f;
                if (reach >= bestReach) continue;
                bestReach = reach;
                nearest = player;
            }
            // Give a nearby human room to play the ball. A pass recipient can still meet a moving pass.
            bool humanOnBall = humanReach < 4.8f && humanReach < bestReach + 4f;
            var presser = humanOnBall && nearest != receiver ? null : nearest;
            pressers[team] = presser;
            bool attacking = humanOnBall || Available(lastTouch) && lastTouch.RoundTeam.Value == team && now - lastTouchAt < 4.1;
            if (!attacking && ballDepth > halfLength * .2f && bestReach < 12f) attacking = true;

            SkateCombat keeper = null;
            float closestGoal = float.PositiveInfinity;
            foreach (var bot in teamBots)
            {
                if (bot == presser) continue;
                float distance = Flat(bot.Position - ownGoal).magnitude - (bot == keepers[team] ? 23f : 0f);
                if (distance >= closestGoal) continue;
                closestGoal = distance;
                keeper = bot;
            }
            // Keep at least one field outlet when a human has a lone bot teammate.
            if (teamBots.Count <= 1 && humanOnBall) keeper = null;
            keepers[team] = keeper;

            int fieldSlot = 0;
            int defenders = Mathf.Clamp((teamBots.Count - 2) / 2, 0, 3);
            foreach (var bot in teamBots)
            {
                if (bot == presser)
                {
                    Vector3 drive = Flat(Goal(arena, 1 - team) - intercept).normalized;
                    Vector3 across = Vector3.Cross(Vector3.up, drive);
                    Vector3 from = Flat(bot.Position - intercept);
                    float front = Vector3.Dot(from, drive);
                    float side = Vector3.Dot(from, across);
                    Vector3 target = front < -.8f && Mathf.Abs(side) <= 3.9f
                        ? intercept + drive * 2.6f
                        : intercept - drive * 3.7f + across * (front > .7f ? Mathf.Sign(side) * 3.8f : 0);
                    if (bot == receiver && velocity.sqrMagnitude > 16f && from.sqrMagnitude > 30f) target = intercept;
                    Assign(bot, Role.Press, target, 25.5f, arena);
                }
                else if (bot == keeper)
                {
                    float line = GoalHalfWidth(arena, team, right) * .85f;
                    float closing = -Vector3.Dot(velocity, axis);
                    float fromGoal = halfLength + ballDepth;
                    bool save = closing > 3.5f && fromGoal < 30f;
                    var coverage = save ? ball + velocity * Mathf.Clamp((fromGoal - 5f) / closing, 0, .95f) : intercept;
                    float lane = Mathf.Clamp(Vector3.Dot(coverage - ownGoal, right) * (save ? 1f : .52f), -line, line);
                    float depth = save ? 6f : Mathf.Lerp(4f, 10f, Mathf.InverseLerp(18f, 55f, fromGoal));
                    if (fromGoal < 9f && Flat(ball - bot.Position).sqrMagnitude < 100f)
                        Assign(bot, Role.Keeper, intercept + axis * 2f, 20f, arena);
                    else
                        Assign(bot, Role.Keeper, ownGoal + axis * depth + right * lane, save ? 22f : 13f, arena);
                }
                else
                {
                    int slot = fieldSlot++;
                    if (slot < defenders)
                    {
                        float lane = (slot - (defenders - 1) * .5f) * Mathf.Min(35f, halfWidth * .48f);
                        float depth = Mathf.Clamp(ballDepth * .62f - halfLength * (attacking ? .32f : .43f),
                            -halfLength + 12f, Mathf.Max(2f, halfLength * .16f));
                        Vector3 guard = center + axis * depth + right * (lane + ballLane * .25f);
                        Assign(bot, Role.Defender, MarkOpponent(players, guard, axis, team), 18f, arena);
                    }
                    else
                    {
                        int wide = slot - defenders;
                        float side = wide % 2 == 0 ? -1 : 1;
                        float laneWidth = Mathf.Clamp(halfWidth * .27f, 13f, 29f);
                        float lane = Mathf.Clamp(ballLane * .42f + side * (wide < 2 ? laneWidth : laneWidth * .53f),
                            -halfWidth + 8f, halfWidth - 8f);
                        float depth = Mathf.Clamp(ballDepth + (attacking ? 14f : -7f) - (wide / 2) * 11f,
                            -halfLength + 17f, halfLength - 9f);
                        Assign(bot, Role.Support, center + axis * depth + right * lane, attacking ? 21.5f : 18.5f, arena);
                    }
                }
            }
        }

        Vector3 MarkOpponent(IReadOnlyList<SkateCombat> players, Vector3 guard, Vector3 axis, int team)
        {
            SkateCombat threat = null;
            float nearest = 26f * 26f;
            foreach (var opponent in players)
            {
                if (!Available(opponent) || opponent.RoundTeam.Value == team || marked.Contains(opponent)) continue;
                float distance = Flat(opponent.Position - guard).sqrMagnitude;
                if (distance >= nearest) continue;
                nearest = distance;
                threat = opponent;
            }
            if (threat == null) return guard;
            marked.Add(threat);
            return Vector3.Lerp(guard, threat.Position + Vector3.ClampMagnitude(Flat(threat.ThrowMomentum) * .2f, 4f) - axis * 4f, .68f);
        }

        void Assign(SkateCombat bot, Role role, Vector3 target, float pace, RoundArena arena)
            => assignments[bot] = new Assignment { Role = role, Target = arena.KeepInside(target), Pace = pace };

        public bool TryTarget(SkateCombat bot, out Vector3 target, out float speed)
        {
            target = default;
            speed = 0;
            if (!assignments.TryGetValue(bot, out var plan)) return false;
            target = plan.Target;
            speed = plan.Pace;
            return true;
        }

        public bool CanKick(SkateCombat bot)
            => assignments.TryGetValue(bot, out var plan) &&
                (plan.Role == Role.Press || plan.Role == Role.Keeper || bot == receiver);

        public Vector3 Kick(SkateCombat bot, Vector3 ball, Vector3 contact, IReadOnlyList<SkateCombat> players,
            RoundArena arena, double now)
        {
            int team = bot.RoundTeam.Value;
            Vector3 goal = Goal(arena, 1 - team);
            Vector3 axis = Flat(goal - Goal(arena, team)).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, axis);
            float opening = GoalHalfWidth(arena, 1 - team, right) * .54f;
            Vector3 leftShot = goal - right * opening, rightShot = goal + right * opening;
            float leftRoom = LaneClearance(ball, leftShot, players, team), rightRoom = LaneClearance(ball, rightShot, players, team);
            Vector3 shot = leftRoom >= rightRoom ? leftShot : rightShot;
            float shotDistance = Flat(shot - ball).magnitude;
            Vector3 shotDirection = Flat(shot - ball).normalized;
            if (shotDistance < 43f && Vector3.Dot(shotDirection, contact) > .56f &&
                Vector3.Dot(shotDirection, axis) > .38f && Mathf.Max(leftRoom, rightRoom) > 2.2f)
                return shotDirection * Mathf.Lerp(21f, 38f, shotDistance / 43f) + Vector3.up * .55f;

            SkateCombat partner = null;
            Vector3 pass = default;
            float best = 0;
            foreach (var player in players)
            {
                if (player == bot || !Available(player) || player.RoundTeam.Value != team) continue;
                var lead = arena.KeepInside(player.Position + Vector3.ClampMagnitude(Flat(player.ThrowMomentum) * .5f, 9f));
                var delta = Flat(lead - ball);
                float length = delta.magnitude;
                if (length < 6 || length > 55f || Vector3.Dot(delta / length, contact) < .34f) continue;
                float advance = Vector3.Dot(delta, axis);
                if (advance < -13f) continue;
                float clear = LaneClearance(ball, lead, players, team);
                if (clear < 2.6f) continue;
                float score = advance * .18f + Mathf.Abs(Vector3.Dot(delta, right)) * .10f +
                    Mathf.Min(9f, clear) - length * .12f + (player.Player.IsBot.Value ? 0f : 1.15f);
                if (score <= best) continue;
                best = score;
                partner = player;
                pass = delta;
            }
            if (partner != null)
            {
                receiver = partner.Player.IsBot.Value ? partner : null;
                float speed = Mathf.Clamp(11 + pass.magnitude * .42f, 14f, 37f);
                passExpires = now + Mathf.Clamp(pass.magnitude / speed * 1.45f + .45f, 1.3f, 3.2f);
                return pass.normalized * speed + Vector3.up * .2f;
            }

            // Keep the ball close while advancing, or clear to a flank when pinned near our goal.
            float lane = Vector3.Dot(ball - arena.ballStart.position, right);
            Vector3 left = axis - right * .65f, rightDribble = axis + right * .65f;
            float edge = PitchWidth(arena, right) * .73f;
            float spaceLeft = LaneClearance(ball, ball + left * 9, players, team) - (lane < -edge ? 12 : 0);
            float spaceRight = LaneClearance(ball, ball + rightDribble * 9, players, team) - (lane > edge ? 12 : 0);
            Vector3 dribble = spaceLeft > spaceRight ? left : rightDribble;
            bool clearGoal = Flat(ball - Goal(arena, team)).sqrMagnitude < 26f * 26f;
            Vector3 dribbleDirection = Vector3.RotateTowards(contact, dribble.normalized, 55f * Mathf.Deg2Rad, 0);
            return dribbleDirection * (clearGoal ? 23f : 10.5f) + Vector3.up * .16f;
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
        static float PitchWidth(RoundArena arena, Vector3 right)
            => Mathf.Abs(right.x) * arena.halfSize.x + Mathf.Abs(right.z) * arena.halfSize.y;

        static float GoalHalfWidth(RoundArena arena, int team, Vector3 right)
        {
            var extents = (team == 0 ? arena.blueGoal : arena.orangeGoal).bounds.extents;
            return Mathf.Abs(right.x) * extents.x + Mathf.Abs(right.z) * extents.z;
        }
    }
}
