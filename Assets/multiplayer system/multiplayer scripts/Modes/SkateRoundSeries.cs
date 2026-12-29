using System;
using System.Collections.Generic;
using System.Linq;
using HitBoss.Multiplayer.Skate;
using HitBoss.Ads;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace HitBoss.Multiplayer
{
    public enum RoundPhase : byte { Waiting, Playing, Results, Complete, Intro }

    public sealed class SkateRoundSeries : NetworkBehaviour
    {
        public static SkateRoundSeries Instance { get; private set; }
        public const int RoundCount = 3;
        const float OpeningBeat = 1.2f, Countdown = 3f, Intermission = 8.5f;
        public const float PodiumRevealDelay = 1.65f;
        const float ResultsPanelDelay = 3.65f;
        const float TrailStartProtection = 3.5f;
        public RoundArena arenaBattle, trailSurvival, lastManStanding, skateFootball;
        public Material trailMaterial;
        public float arenaSeconds = 75, trailSeconds = 75, platformSeconds = 80, footballSeconds = 90;
        public float finalResultsSeconds = 12;

        public readonly NetworkVariable<RoundMode> Mode = new NetworkVariable<RoundMode>();
        public readonly NetworkVariable<RoundPhase> Phase = new NetworkVariable<RoundPhase>();
        public readonly NetworkVariable<int> Round = new NetworkVariable<int>();
        public readonly NetworkVariable<int> TotalRounds = new NetworkVariable<int>(RoundCount);
        public readonly NetworkVariable<double> GoAt = new NetworkVariable<double>();
        public readonly NetworkVariable<double> EndsAt = new NetworkVariable<double>();
        public readonly NetworkVariable<int> BlueGoals = new NetworkVariable<int>();
        public readonly NetworkVariable<int> OrangeGoals = new NetworkVariable<int>();
        public readonly NetworkVariable<Vector3> BallPosition = new NetworkVariable<Vector3>();
        readonly NetworkVariable<int> dropped = new NetworkVariable<int>();
        readonly NetworkVariable<int> warning = new NetworkVariable<int>(-1);
        public readonly NetworkVariable<FixedString512Bytes> Winner = new NetworkVariable<FixedString512Bytes>();

        readonly List<SkateCombat> players = new List<SkateCombat>();
        readonly List<SkateCombat> active = new List<SkateCombat>();
        readonly List<RoundTrails.Hit> trailHits = new List<RoundTrails.Hit>();
        readonly List<SkateCombat> fallen = new List<SkateCombat>();
        readonly Dictionary<ulong, PlatformHop> platformHops = new Dictionary<ulong, PlatformHop>();
        readonly Dictionary<ulong, TrailSteering> trailSteering = new Dictionary<ulong, TrailSteering>();
        static readonly float[] TrailTurnAngles = { 0, -24, 24, -48, 48, -76, 76, -110, 110, 160, -160 };
        struct TrailSteering { public Vector3 Direction; public float Pace; public double RefreshAt; }
        sealed class PlatformHop
        {
            public int From = -1, To = -1, Previous = -1;
            public double Next;
            public bool Launched;
        }
        readonly RoundTrails trails = new RoundTrails();
        readonly BattleBotAI battle = new BattleBotAI();
        readonly FootballTeamAI football = new FootballTeamAI();
        RoundMode[] order;
        SkateMatchRules race;
        RoundArena arena;
        Transform ball;
        Rigidbody ballBody;
        Vector3[] platformStarts;
        RoundMode presentedMode;
        bool presented, leaving;
        int lastWarning = -1;
        MaterialPropertyBlock warningProperties;
        float nextBallKick, lastBallSync;
        double platformAt, nextPlatform, ballLiveAt;
        double nextTrailSample;
        int population;

        public bool IsRace => Mode.Value == RoundMode.SkateRace;
        public bool HasCombat => IsRace || Mode.Value == RoundMode.ArenaBattle;
        public bool Walking => Mode.Value == RoundMode.LastManStanding;
        public bool IsSurvival => Walking || Mode.Value == RoundMode.TrailSurvival;
        public bool ShowsResults => Phase.Value == RoundPhase.Results || Phase.Value == RoundPhase.Complete;
        public bool IsChampionship => TotalRounds.Value > 1;
        public bool IsFinalResult => Phase.Value == RoundPhase.Complete || (!IsChampionship && ShowsResults);
        float ResultsDuration => IsChampionship ? Intermission : finalResultsSeconds;
        public bool OnPodium => Phase.Value == RoundPhase.Intro || ShowsResults;
        public float PodiumTime => Phase.Value == RoundPhase.Complete ? Intermission :
            Mathf.Max(0, ResultsDuration - (float)(EndsAt.Value - Now));
        public bool ShowResultsPanel => Phase.Value == RoundPhase.Complete || ShowsResults && PodiumTime >= ResultsPanelDelay;
        public double Now => NetworkManager.ServerTime.Time;
        public RoundArena Arena => arena;

        public override void OnNetworkSpawn()
        {
            Instance = this;
            race = MatchConnection.Instance?.ActiveRules as SkateMatchRules;
            gameObject.AddComponent<RoundPodium>().Bind(this, race != null ? race.SceneHud?.timerText?.font : null);
            if (IsClient && race != null) gameObject.AddComponent<SkateRoundHud>().Bind(this, race);
        }
        public override void OnNetworkDespawn()
        {
            DestroyArena();
            if (Instance == this) Instance = null;
        }

        public static RoundMode[] DrawModes(System.Random random)
        {
            var all = (RoundMode[])Enum.GetValues(typeof(RoundMode));
            for (int i = 0; i < RoundCount; i++)
            {
                int next = random.Next(i, all.Length);
                (all[i], all[next]) = (all[next], all[i]);
            }
            return all.Take(RoundCount).ToArray();
        }

        internal static RoundMode[] MatchOrder(RoundMode? challenge, System.Random random)
            => challenge.HasValue ? new[] { challenge.Value } : DrawModes(random);

        public void BeginServer(RoundMode? challenge = null)
        {
            if (!IsServer || order != null || race == null) return;
            order = MatchOrder(challenge, new System.Random(Guid.NewGuid().GetHashCode()));
            TotalRounds.Value = order.Length;
            CollectPlayers();
            players.Sort((a, b) => a.NetworkObjectId.CompareTo(b.NetworkObjectId));
            for (int i = 0; i < players.Count; i++)
            {
                var player = players[i];
                player.PodiumSlot.Value = i;
                player.SeriesPoints.Value = player.RoundWins.Value = 0;
                player.RoundPlacement.Value = player.LastRoundPoints.Value = 0;
            }
            StartRound(1);
        }

        void StartRound(int index)
        {
            CollectPlayers();
            if (players.Count == 0) { FinishSeries(); return; }
            players.Sort((a, b) => a.NetworkObjectId.CompareTo(b.NetworkObjectId));
            Round.Value = index;
            Mode.Value = order[index - 1];
            GoAt.Value = Now + OpeningBeat + Countdown;
            EndsAt.Value = GoAt.Value + Duration(Mode.Value);
            Phase.Value = RoundPhase.Intro;
            race.ClearRoundObjects();
            EnterPodiumForStandings(false);
        }

        void BeginChallenge()
        {
            CollectPlayers();
            players.Sort((a, b) => a.NetworkObjectId.CompareTo(b.NetworkObjectId));
            Phase.Value = RoundPhase.Playing;
            population = players.Count;
            warning.Value = -1;
            dropped.Value = 0;
            nextPlatform = GoAt.Value + 5;
            platformAt = 0;
            platformHops.Clear();
            trailSteering.Clear();
            battle.Clear();
            nextTrailSample = 0;
            BlueGoals.Value = OrangeGoals.Value = 0;
            race.ClearRoundObjects();
            PresentArena();

            // Spread humans across both football teams before filling slots with bots.
            if (Mode.Value == RoundMode.SkateFootball)
            {
                var random = new System.Random();
                var teams = players.OrderBy(p => p.Player.IsBot.Value).ThenBy(_ => random.Next()).ToArray();
                for (int i = 0; i < teams.Length; i++) teams[i].RoundTeam.Value = i % 2;
            }

            int blue = 0, orange = 0;
            for (int i = 0; i < players.Count; i++)
            {
                var player = players[i];
                int slot = i;
                if (Mode.Value == RoundMode.SkateFootball)
                    slot = player.RoundTeam.Value == 0 ? blue++ * 2 : orange++ * 2 + 1;
                else player.RoundTeam.Value = -1;
                var pose = IsRace ? race.SpawnPose(slot) : arena.StartPose(slot);
                player.ResetForRound(pose, GoAt.Value, Walking);
                if (Mode.Value == RoundMode.TrailSurvival) player.ProtectedUntil.Value = GoAt.Value + TrailStartProtection;
            }
            if (IsRace)
            {
                race.BeginRace(GoAt.Value);
            }
            else if (Mode.Value == RoundMode.ArenaBattle) race.BeginArena(GoAt.Value, arena.boxes);
            else if (Mode.Value == RoundMode.SkateFootball) ResetBall(GoAt.Value);
        }

        float Duration(RoundMode mode)
        {
            switch (mode)
            {
                case RoundMode.ArenaBattle: return arenaSeconds;
                case RoundMode.TrailSurvival: return trailSeconds;
                case RoundMode.LastManStanding: return platformSeconds;
                case RoundMode.SkateFootball: return footballSeconds;
                default: return race.raceTimeoutSeconds;
            }
        }

        void CollectPlayers()
        {
            players.Clear();
            foreach (var player in SkateCombat.Players)
                if (player != null && player.IsSpawned && player.Active) players.Add(player);
        }

        void FixedUpdate()
        {
            if (!IsSpawned || !IsServer || order == null) return;
            double now = Now;
            if (Phase.Value == RoundPhase.Intro)
            {
                if (now >= GoAt.Value) BeginChallenge();
                return;
            }
            if (Phase.Value == RoundPhase.Results)
            {
                if (IsChampionship && now >= EndsAt.Value)
                {
                    if (Round.Value == order.Length) FinishSeries();
                    else StartRound(Round.Value + 1);
                }
                return;
            }
            if (Phase.Value != RoundPhase.Playing || now < GoAt.Value) return;
            CollectPlayers();
            if (IsRace)
            {
                if (players.Count > 0) EndsAt.Value = players[0].RaceClosesAt.Value;
                if (!race.Running) CloseRound();
                return;
            }
            if (arena == null) return;
            if (now >= EndsAt.Value) { CloseRound(); return; }
            if (Mode.Value == RoundMode.SkateFootball) UpdateFootball(now);
            else if (Walking) { UpdatePlatforms(now); UpdatePlatformSurvival(); }
            else if (Mode.Value == RoundMode.TrailSurvival) UpdateTrailBattle(now);
        }

        void UpdateTrailBattle(double now)
        {
            if (now < nextTrailSample) return;
            nextTrailSample = nextTrailSample > 0 ? Math.Max(now + .001, nextTrailSample + .05) : now + .05;
            trails.Sample(players, now, trailHits);
            foreach (var hit in trailHits)
            {
                var owner = players.Find(player => player.NetworkObjectId == hit.Owner);
                hit.Victim.TrailKnockout(owner, hit.Origin, SafeTrailSpawn(hit.Victim), false);
            }
            foreach (var player in players)
            {
                var local = player.Position - arena.transform.position;
                if (!player.Downed.Value && (player.Position.y < arena.Floor - 3 ||
                    Mathf.Abs(local.x) > arena.halfSize.x + 1 || Mathf.Abs(local.z) > arena.halfSize.y + 1))
                    player.TrailKnockout(null, player.Position, SafeTrailSpawn(player), true);
            }
        }

        Pose SafeTrailSpawn(SkateCombat player)
        {
            Pose best = player.RoundSpawn;
            float bestScore = float.NegativeInfinity;
            double now = Now;
            foreach (var start in arena.starts)
            {
                var position = start.position;
                float clearanceSquared = 32f * 32f;
                foreach (var other in players)
                    if (other != player && !other.Downed.Value)
                        clearanceSquared = Mathf.Min(clearanceSquared, (other.Position - position).sqrMagnitude);
                var path = position - Vector3.up * .35f;
                float score = Mathf.Sqrt(clearanceSquared) - Vector3.Distance(player.Position, position) * .065f;
                if (trails.Danger(path, path + start.forward * 11f, player.NetworkObjectId, now)) score -= 80f;
                if (score <= bestScore) continue;
                bestScore = score;
                best = new Pose(start.position, start.rotation);
            }
            return best;
        }

        void UpdatePlatformSurvival()
        {
            active.Clear();
            active.AddRange(players.Where(p => !p.HasFinishedRace));
            fallen.Clear();
            foreach (var player in active)
                if (player.Position.y < arena.Floor - 3f) fallen.Add(player);
            int survivors = active.Count - fallen.Count;
            foreach (var player in fallen) player.EliminateAt(survivors + 1);
            if (survivors <= 1 && population > 1) CloseRound();
        }

        void UpdatePlatforms(double now)
        {
            if (warning.Value >= 0)
            {
                if (now < platformAt) return;
                dropped.Value |= 1 << warning.Value;
                warning.Value = -1;
                nextPlatform = now + Mathf.Lerp(1.55f, .2f, Mathf.InverseLerp(0, 50, (float)(now - GoAt.Value)));
                return;
            }
            if (now < nextPlatform) return;
            var remaining = Enumerable.Range(0, arena.platforms.Length).Where(i => !IsDropped(i)).ToArray();
            if (remaining.Length == 0) return;
            warning.Value = remaining[UnityEngine.Random.Range(0, remaining.Length)];
            platformAt = now + (remaining.Length == 1 ? 3 : 1.6);
        }

        bool IsDropped(int index) => (dropped.Value & (1 << index)) != 0;

        void UpdateFootball(double now)
        {
            if (ballBody == null) return;
            Vector3 position = ballBody.position;
            Vector3 ballVelocity = ballBody.isKinematic ? Vector3.zero : ballBody.linearVelocity;
            football.Plan(players, arena, position, ballVelocity, now);
            if (now < ballLiveAt) return;
            if (ballBody.isKinematic)
            {
                ballBody.isKinematic = false;
                ballBody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            }
            if (arena.blueGoal.bounds.Contains(position) || arena.orangeGoal.bounds.Contains(position))
            {
                // The blue team defends the blue goal.
                if (arena.blueGoal.bounds.Contains(position)) OrangeGoals.Value++;
                else BlueGoals.Value++;
                ResetBall(now + 1.25);
                return;
            }
            if (!arena.PlayArea.Contains(position) || position.y < arena.Floor - 2)
            {
                ResetBall(now + .6);
                return;
            }
            if (Time.time >= nextBallKick)
            {
                SkateCombat kicker = null;
                Vector3 kick = Vector3.zero;
                float reach = 3.6f;
                foreach (var p in players)
                {
                    var delta = position - p.Position; delta.y = 0;
                    if (!p.CanAct || delta.sqrMagnitude > reach || Mathf.Abs(position.y - p.Position.y) > 2 ||
                        (p.Player.IsBot.Value && !football.CanKick(p))) continue;
                    Vector3 speed = p.ThrowMomentum; speed.y = 0;
                    Vector3 direction = delta.sqrMagnitude > .01f ? delta.normalized : p.Player.movement.transform.forward;
                    if (p.SlideSpeed <= 0 && (Vector3.Dot(speed, direction) < 1.5f ||
                        Vector3.Dot(speed - ballVelocity, direction) < .85f)) continue;
                    kicker = p;
                    reach = delta.sqrMagnitude;
                    var strike = (direction + speed.normalized * .45f).normalized;
                    kick = strike * Mathf.Clamp(6 + speed.magnitude * .62f + (p.SlideSpeed > 0 ? 7 : 0), 6, 32)
                        + Vector3.up * (p.SlideSpeed > 0 ? 2 : .45f);
                }
                if (kicker != null)
                {
                    bool bot = kicker.Player.IsBot.Value;
                    if (bot)
                    {
                        Vector3 contact = kick;
                        contact.y = 0;
                        kick = football.Kick(kicker, position, contact.normalized, players, arena, now);
                    }
                    // Rolling momentum carries through a strike, especially on glancing dribbles.
                    Vector3 outgoing = Vector3.Lerp(ballVelocity, kick, bot ? .84f : .9f);
                    ballBody.AddForce(outgoing - ballVelocity, ForceMode.VelocityChange);
                    football.RegisterTouch(kicker, now);
                    nextBallKick = Time.time + (bot ? .24f : .17f);
                }
            }
            if (Time.time - lastBallSync >= .05f) { BallPosition.Value = ballBody.position; lastBallSync = Time.time; }
        }

        void ResetBall(double readyAt)
        {
            football.Reset();
            ballLiveAt = readyAt;
            nextBallKick = Time.time + .25f;
            if (!ballBody.isKinematic) ballBody.linearVelocity = ballBody.angularVelocity = Vector3.zero;
            ballBody.collisionDetectionMode = CollisionDetectionMode.Discrete;
            ballBody.isKinematic = true;
            ballBody.position = arena.ballStart.position;
            ballBody.rotation = Quaternion.identity;
            BallPosition.Value = ballBody.position;
        }

        void CloseRound()
        {
            if (Phase.Value != RoundPhase.Playing) return;
            CollectPlayers();
            race.ClearRoundObjects();
            if (Mode.Value == RoundMode.SkateFootball)
            {
                foreach (var p in players)
                {
                    bool tie = BlueGoals.Value == OrangeGoals.Value;
                    bool won = !tie && (p.RoundTeam.Value == 0) == (BlueGoals.Value > OrangeGoals.Value);
                    Award(p, tie || won ? 1 : 2, tie ? 14 : won ? 20 : 8, won);
                }
            }
            else
            {
                var ranked = players.OrderBy(p => RankKey(p)).ThenBy(p => TieKey(p)).ToArray();
                int place = 1;
                for (int i = 0; i < ranked.Length; i++)
                {
                    if (i > 0 && (RankKey(ranked[i]) != RankKey(ranked[i - 1]) || TieKey(ranked[i]) != TieKey(ranked[i - 1])))
                        place = i + 1;
                    int points = population <= 1 ? 20 : Mathf.Clamp(20 - Mathf.RoundToInt((place - 1) * 19f / (population - 1)), 1, 20);
                    Award(ranked[i], place, points, place == 1);
                }
            }
            if (!IsChampionship) RecordWinner();
            EndsAt.Value = Now + ResultsDuration;
            Phase.Value = RoundPhase.Results;
            EnterPodiumForStandings(true);
        }

        void EnterPodiumForStandings(bool beforeRoundAward)
        {
            bool footballDraw = Mode.Value == RoundMode.SkateFootball && BlueGoals.Value == OrangeGoals.Value;
            foreach (var player in players)
            {
                int rank = Round.Value > 1 ? SeriesStandings.Place(players, player, beforeRoundAward, footballDraw) : 0;
                player.EnterPodium(RoundPodium.PoseFor(player.PodiumSlot.Value, RoundPodium.HeightFor(rank, players.Count)));
            }
        }

        int RankKey(SkateCombat p)
        {
            if (Mode.Value == RoundMode.ArenaBattle || Mode.Value == RoundMode.TrailSurvival) return -p.RoundKills;
            if (IsRace) return p.RacePlace.Value > 0 ? p.RacePlace.Value : int.MaxValue;
            return p.FinishPlace.Value > 0 ? p.FinishPlace.Value : 1;
        }
        int TieKey(SkateCombat p) => Mode.Value == RoundMode.ArenaBattle || Mode.Value == RoundMode.TrailSurvival ? p.RoundDeaths : 0;

        static void Award(SkateCombat p, int place, int points, bool won)
        {
            p.RoundPlacement.Value = place;
            p.LastRoundPoints.Value = points;
            p.SeriesPoints.Value += points;
            if (won) p.RoundWins.Value++;
            p.RoundLocked.Value = true;
        }

        void FinishSeries()
        {
            CollectPlayers();
            RecordWinner();
            Phase.Value = RoundPhase.Complete;
            EndsAt.Value = Now + finalResultsSeconds;
        }

        void RecordWinner()
        {
            var top = players.OrderByDescending(p => p.SeriesPoints.Value).ThenByDescending(p => p.RoundWins.Value).FirstOrDefault();
            if (top != null)
            {
                var tied = players.Where(p => p.SeriesPoints.Value == top.SeriesPoints.Value && p.RoundWins.Value == top.RoundWins.Value).ToArray();
                Winner.Value = new FixedString512Bytes(tied.Length == 1 ? top.Player.Username.Value.ToString() : tied.Length + " players tied");
            }
        }

        void Update()
        {
            if (!IsSpawned || Round.Value == 0) return;
            PresentArena();
            if (arena != null && IsClient)
            {
                if (Mode.Value == RoundMode.TrailSurvival && Phase.Value == RoundPhase.Playing && Now >= GoAt.Value)
                {
                    var camera = SkateCombatEffects.ViewCamera();
                    var view = camera != null ? camera.transform.position : arena.transform.position;
                    trails.Draw(SkateCombat.Players, arena.transform, trailMaterial, view, Now);
                }
                else if (Mode.Value == RoundMode.TrailSurvival && ShowsResults) trails.StopDrawing(Now);
                if (ball != null && !IsServer)
                    ball.position = (ball.position - BallPosition.Value).sqrMagnitude > 25 ? BallPosition.Value
                        : Vector3.Lerp(ball.position, BallPosition.Value, 1 - Mathf.Exp(-19 * Time.deltaTime));
            }
            if (IsFinalResult && !leaving && Now >= EndsAt.Value)
            {
                var rooms = RoomManager.Instance;
                if (rooms == null || rooms.Busy) return;
                leaving = true;
                LevelPlayAdsManager.Instance?.ShowMatchEndInterstitial();
                _ = rooms.LeaveAsync();
            }
        }

        void PresentArena()
        {
            if (Phase.Value != RoundPhase.Playing) return;
            if (presented && presentedMode == Mode.Value) return;
            DestroyArena();
            presented = true;
            presentedMode = Mode.Value;
            race?.SetRacePresentation(IsRace);
            var prefab = presentedMode == RoundMode.ArenaBattle ? arenaBattle : presentedMode == RoundMode.TrailSurvival ? trailSurvival
                : presentedMode == RoundMode.LastManStanding ? lastManStanding : presentedMode == RoundMode.SkateFootball ? skateFootball : null;
            if (prefab == null) return;
            arena = Instantiate(prefab);
            if (Walking) platformStarts = arena.platforms.Select(p => p.localPosition).ToArray();
            if (presentedMode != RoundMode.SkateFootball) return;
            ball = Instantiate(arena.ballVisual, arena.ballStart.position, Quaternion.identity, arena.transform).transform;
            if (IsServer)
            {
                ballBody = ball.GetComponent<Rigidbody>();
                ballBody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            }
            else
            {
                foreach (var c in ball.GetComponentsInChildren<Collider>()) c.enabled = false;
                var body = ball.GetComponent<Rigidbody>();
                if (body != null) body.isKinematic = true;
            }
        }

        void LateUpdate()
        {
            if (arena == null || !Walking || platformStarts == null) return;
            for (int i = 0; i < platformStarts.Length; i++)
            {
                var platform = arena.platforms[i];
                bool fall = IsDropped(i);
                var collider = platform.GetComponent<Collider>();
                if (collider != null && collider.enabled == fall) collider.enabled = !fall;
                if (fall)
                {
                    platform.localPosition += Vector3.down * (13 * Time.deltaTime);
                    if (platform.localPosition.y < platformStarts[i].y - 16) platform.gameObject.SetActive(false);
                }
                else if (i == warning.Value)
                    platform.localPosition = platformStarts[i] + Vector3.right * (Mathf.Sin(Time.time * 37) * .09f);
                if (i == warning.Value || i == lastWarning)
                {
                    var renderer = platform.GetComponent<Renderer>();
                    if (renderer == null) continue;
                    warningProperties ??= new MaterialPropertyBlock();
                    warningProperties.Clear();
                    if (i == warning.Value)
                        warningProperties.SetColor("_BaseColor", Color.Lerp(new Color(.68f,.10f,.10f), new Color(1,.73f,.14f),
                            Mathf.PingPong(Time.time * 5, 1)));
                    renderer.SetPropertyBlock(warningProperties);
                }
            }
            lastWarning = warning.Value;
        }

        void DestroyArena()
        {
            trails.Clear();
            if (arena != null) Destroy(arena.gameObject);
            arena = null; ball = null; ballBody = null; platformStarts = null; lastWarning = -1;
        }

        public bool TryBotTarget(SkateCombat bot, out Vector3 target, out bool jump, out float pace)
        {
            target = default; jump = false;
            pace = 0;
            if (IsRace || arena == null || Phase.Value != RoundPhase.Playing) return false;
            switch (Mode.Value)
            {
                case RoundMode.ArenaBattle:
                    battle.Target(bot, players, arena, Now, out target, out pace);
                    return true;
                case RoundMode.SkateFootball:
                    if (!football.TryTarget(bot, out target, out pace)) target = bot.Position;
                    return true;
                case RoundMode.LastManStanding:
                    target = PlatformTarget(bot, out jump);
                    return true;
                case RoundMode.TrailSurvival:
                    var plan = TrailBotPlan(bot);
                    target = bot.Position + plan.Direction * 10f;
                    pace = plan.Pace;
                    return true;
                default:
                    return false;
            }
        }

        internal bool RecoverArenaBot(SkateCombat bot)
        {
            if (!IsServer || !bot.CanAct || arena == null) return false;
            if (Mode.Value == RoundMode.TrailSurvival)
            {
                bot.RepositionStuckBot(SafeTrailSpawn(bot));
                trailSteering.Remove(bot.NetworkObjectId);
                return true;
            }
            if (Mode.Value != RoundMode.ArenaBattle) return false;
            Transform best = null;
            float distance = float.PositiveInfinity;
            foreach (var start in arena.starts)
            {
                float delta = (bot.Position - start.position).sqrMagnitude;
                if (delta >= distance || delta < 25f) continue;
                bool occupied = false;
                foreach (var other in players)
                    if (other != bot && other.CanAct && (start.position - other.Position).sqrMagnitude < 64f)
                    { occupied = true; break; }
                if (occupied) continue;
                best = start;
                distance = delta;
            }
            if (best == null) return false;
            bot.RepositionStuckBot(new Pose(best.position, best.rotation));
            return true;
        }

        TrailSteering TrailBotPlan(SkateCombat bot)
        {
            double now = Now;
            ulong id = bot.NetworkObjectId;
            if (trailSteering.TryGetValue(id, out var cached) && now < cached.RefreshAt) return cached;

            Vector3 position = bot.Position;
            Vector3 forward = bot.Player.movement.transform.forward;
            forward.y = 0;
            forward.Normalize();
            float cruise = bot.Player.movement.skateForwardSpeed;
            float look = Mathf.Clamp(bot.ThrowMomentum.magnitude * .8f, 11f, 19f);
            Vector3 focus = arena.transform.position;
            float nearest = 64f * 64f;
            foreach (var other in players)
            {
                if (other == bot || !other.CanAct || other.IsProtected) continue;
                Vector3 offset = other.Position - position;
                float distance = offset.sqrMagnitude;
                if (distance < 9f || distance >= nearest || Vector3.Dot(offset, forward) < -5f) continue;
                nearest = distance;
                focus = arena.KeepInside(other.Position + Vector3.ClampMagnitude(other.ThrowMomentum * .65f, 10f));
            }
            Vector3 seek = focus - position;
            seek.y = 0;
            seek.Normalize();
            Vector3 direction = Vector3.zero;
            float pace = cruise * .58f;
            float best = float.NegativeInfinity;
            var playArea = arena.PlayArea;
            foreach (float angle in TrailTurnAngles)
            {
                float turn = Mathf.Abs(angle);
                var heading = Quaternion.Euler(0, angle, 0) * forward;
                var entry = Quaternion.Euler(0, Mathf.Clamp(angle * .5f, -38f, 38f), 0) * forward;
                float approach = turn > 75 ? 2.7f : look * .42f;
                Vector3 corner = position + entry * approach;
                Vector3 end = corner + heading * (look - approach);
                if (!playArea.Contains(end)) continue;
                bool hazard = trails.Danger(position, corner, id, now) || trails.Danger(corner, end, id, now);
                float value = Vector3.Dot(heading, seek) * 4.2f - turn * .035f;
                if (hazard) value -= 40f;
                if (value <= best || arena.ObstacleDistance(position, entry, approach) < approach ||
                    arena.ObstacleDistance(corner, heading, look - approach) < look - approach) continue;
                best = value;
                direction = heading;
                pace = cruise * (hazard ? .58f : Mathf.Lerp(1, .58f, Mathf.InverseLerp(25, 105, turn)));
            }
            if (direction == Vector3.zero && cached.Direction != Vector3.zero)
                direction = cached.Direction;
            if (direction == Vector3.zero) direction = seek == Vector3.zero ? forward : seek;
            var plan = new TrailSteering { Direction = direction, Pace = pace, RefreshAt = now + .14 + (id % 5) * .011 };
            trailSteering[id] = plan;
            return plan;
        }

        Vector3 PlatformTarget(SkateCombat bot, out bool jump)
        {
            jump = false;
            if (!platformHops.TryGetValue(bot.NetworkObjectId, out var hop))
            {
                hop = new PlatformHop { Next = Now + UnityEngine.Random.Range(.3f, 2f) };
                platformHops.Add(bot.NetworkObjectId, hop);
            }
            if (hop.To >= 0)
            {
                var destination = arena.platforms[hop.To].position;
                if (IsDropped(hop.To) || !hop.Launched && hop.To == warning.Value)
                    hop.To = -1;
                else if (PlanarDistance(bot.Position, destination) <= 1.1f && bot.Position.y < arena.Floor + 1.4f)
                {
                    hop.Previous = hop.From;
                    hop.To = -1;
                    hop.Next = Now + UnityEngine.Random.Range(.45f, 1.45f);
                    return destination;
                }
                else
                {
                    var source = arena.platforms[hop.From].position;
                    var direction = destination - source;
                    direction.y = 0;
                    var edge = source + direction.normalized * 1.3f;
                    hop.Launched |= PlanarDistance(bot.Position, edge) < .6f || IsDropped(hop.From);
                    jump = hop.Launched;
                    return jump ? destination : edge;
                }
            }
            int current = -1;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < arena.platforms.Length; i++)
            {
                var distance = PlanarDistance(arena.platforms[i].position, bot.Position);
                if (!IsDropped(i) && distance < nearest) { nearest = distance; current = i; }
            }
            if (current < 0) return bot.Position;
            Vector3 center = arena.platforms[current].position;
            if (current != warning.Value && Now < hop.Next)
            {
                float angle = (float)Now * 2.1f + bot.NetworkObjectId % 13;
                return center + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * .55f;
            }
            var choices = Enumerable.Range(0, arena.platforms.Length)
                .Where(i => i != current && i != warning.Value && !IsDropped(i) &&
                    PlanarDistance(arena.platforms[i].position, center) <= 5.8f)
                .Select(i => new { Index = i, Cost = (i == hop.Previous ? 2 : 0) +
                    players.Count(p => p != bot && !p.HasFinishedRace && PlanarDistance(p.Position, arena.platforms[i].position) < 2.5f) * 3 +
                    platformHops.Values.Count(plan => plan.To == i) * 2 + UnityEngine.Random.value })
                .OrderBy(candidate => candidate.Cost).FirstOrDefault();
            if (choices == null) { hop.Next = Now + .4; return center; }
            hop.From = current;
            hop.To = choices.Index;
            hop.Launched = false;
            return center + (arena.platforms[hop.To].position - center).normalized * 1.3f;
        }

        static float PlanarDistance(Vector3 a, Vector3 b)
        {
            var delta = a - b;
            delta.y = 0;
            return delta.magnitude;
        }
    }
}
