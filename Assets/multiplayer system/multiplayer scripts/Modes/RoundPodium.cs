using HitBoss.Multiplayer.Skate;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace HitBoss.Multiplayer
{
    // The stage is rendered locally. The host supplies each player's slot, rank and reveal time.
    [DefaultExecutionOrder(-100)]
    internal sealed class RoundPodium : MonoBehaviour
    {
        const int BlockCount = 25;
        const float Spacing = 3.35f;
        internal const float LevelHeight = 1.15f;
        static readonly Vector3 Stage = new Vector3(0, 0, 2450);
        static readonly Quaternion FaceAudience = Quaternion.Euler(0, 180, 0);
        static readonly int[] GridAxis = { 0, -1, 1, -2, 2 };
        static readonly Color Blue = new Color(.12f, .28f, .58f);
        static readonly Color Gold = new Color(1f, .69f, .14f);
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int LegacyColor = Shader.PropertyToID("_Color");

        readonly Transform[] blocks = new Transform[BlockCount];
        readonly MeshRenderer[] faces = new MeshRenderer[BlockCount];
        readonly TMP_Text[] ranks = new TMP_Text[BlockCount];
        readonly int[] displayedRank = new int[BlockCount];
        readonly int[] seenFrame = new int[BlockCount];
        SkateRoundSeries series;
        TMP_FontAsset font;
        GameObject stage;
        Material material;
        MaterialPropertyBlock paint;
        bool celebrated;

        public void Bind(SkateRoundSeries value, TMP_FontAsset labelFont)
        {
            series = value;
            font = labelFont;
        }

        static Vector3 Tile(int slot)
        {
            slot = Mathf.Clamp(slot, 0, BlockCount - 1);
            return Stage + new Vector3(GridAxis[slot % 5] * Spacing, 0, GridAxis[slot / 5] * Spacing);
        }

        internal static Pose PoseFor(int slot, float height)
            => new Pose(Tile(slot) + Vector3.up * (height + .92f), FaceAudience);

        internal static float HeightFor(int rank, int population)
            => rank == 0 ? LevelHeight : Mathf.Lerp(3.35f, .38f, (rank - 1f) / Mathf.Max(1, population - 1));

        internal static void CameraView(Camera camera, float seconds, out Vector3 position, out Quaternion rotation)
        {
            const float fieldOfView = 43f;
            float fit = Mathf.Max(1f, 1.35f / Mathf.Max(.45f, camera.aspect));
            float pushIn = Mathf.SmoothStep(0, 1, Mathf.Clamp01(seconds / 2.25f));
            float orbit = 16f * Mathf.Sin(seconds * .68f - .9f);
            Vector3 focus = Stage + Vector3.up * 1.8f;
            var offset = new Vector3(0, Mathf.Lerp(19.6f, 18.2f, pushIn), -Mathf.Lerp(28f, 24.8f, pushIn));
            position = focus + Quaternion.Euler(0, orbit, 0) * offset * fit;
            rotation = Quaternion.LookRotation(focus - position);
            camera.fieldOfView = fieldOfView;
        }

        void LateUpdate()
        {
            bool visible = series != null && series.IsSpawned && series.OnPodium;
            if (!visible)
            {
                if (stage != null && stage.activeSelf) stage.SetActive(false);
                celebrated = false;
                return;
            }
            if (series.IsClient && stage == null) Build();
            if (stage != null && !stage.activeSelf) stage.SetActive(true);

            bool results = series.ShowsResults;
            float time = series.PodiumTime;
            float rise = results ? Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.5f, SkateRoundSeries.PodiumRevealDelay, time)) : 1f;
            bool revealed = results && time >= SkateRoundSeries.PodiumRevealDelay;
            bool hasPreviousStanding = series.Round.Value > 1;
            bool footballDraw = series.Mode.Value == RoundMode.SkateFootball && series.BlueGoals.Value == series.OrangeGoals.Value;
            var players = SkateCombat.Players;
            int population = 0;
            foreach (var player in players)
                if (player != null && player.IsSpawned && player.Active) population++;
            int bursts = 0;
            foreach (var player in players)
            {
                if (player == null || !player.IsSpawned || !player.Active) continue;
                int slot = player.PodiumSlot.Value;
                if (slot < 0 || slot >= BlockCount) continue;
                int rank = results || hasPreviousStanding ? SeriesStandings.Place(players, player) : 0;
                int previous = results && hasPreviousStanding && !revealed
                    ? SeriesStandings.Place(players, player, true, footballDraw) : 0;
                float height = results && !revealed
                    ? Mathf.Lerp(HeightFor(previous, population), HeightFor(rank, population), rise)
                    : HeightFor(rank, population);
                var pose = PoseFor(slot, height);
                player.SetPodiumPosition(pose.position);
                if (stage == null) continue;
                if (blocks[slot] == null) BuildBlock(slot);
                seenFrame[slot] = Time.frameCount;
                if (!blocks[slot].gameObject.activeSelf) blocks[slot].gameObject.SetActive(true);
                blocks[slot].position = Tile(slot) + Vector3.up * height;
                ApplyRank(slot, results && !revealed ? previous : rank);
                if (revealed && !celebrated && rank >= 1 && rank <= 3 && bursts < 3)
                {
                    SkateCombatEffects.SpawnPodiumConfetti(pose.position + Vector3.up * .55f);
                    bursts++;
                }
            }
            for (int slot = 0; slot < BlockCount; slot++)
                if (blocks[slot] != null && seenFrame[slot] != Time.frameCount)
                    blocks[slot].gameObject.SetActive(false);
            if (revealed || !results) celebrated = revealed;
        }

        void Build()
        {
            stage = new GameObject("Challenge Podium Lobby");
            stage.transform.SetParent(transform, false);
            stage.transform.position = Stage;
            paint = new MaterialPropertyBlock();
            material = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"))
                { name = "Challenge podium surface" };
            Color navy = new Color(.045f, .08f, .18f);
            Cube("Stage base", stage.transform, Vector3.down * .32f, new Vector3(19, .64f, 19), navy);
            for (int side = -1; side <= 1; side += 2)
            {
                Cube("Edge light", stage.transform, new Vector3(side * 9.15f, .02f, 0),
                    new Vector3(.12f, .09f, 18.4f), new Color(.12f, .83f, 1f));
                Cube("Edge light", stage.transform, new Vector3(0, .02f, side * 9.15f),
                    new Vector3(18.4f, .09f, .12f), new Color(.49f, .28f, 1f));
            }
        }

        void BuildBlock(int slot)
        {
            var block = new GameObject("Player block " + (slot + 1)).transform;
            block.SetParent(stage.transform, false);
            blocks[slot] = block;
            faces[slot] = Cube("Block", block, Vector3.down * 1.92f, new Vector3(2.65f, 3.5f, 2.65f), Blue);
            Cube("Top", block, Vector3.down * .085f, new Vector3(2.76f, .17f, 2.76f), new Color(.28f, .67f, .94f));
            var plate = new GameObject("Placement", typeof(RectTransform));
            var rect = plate.GetComponent<RectTransform>();
            rect.SetParent(block, false);
            rect.localPosition = new Vector3(0, -.44f, -1.335f);
            rect.sizeDelta = new Vector2(2.4f, .7f);
            var label = plate.AddComponent<TextMeshPro>();
            if (font != null) label.font = font;
            label.fontSize = 5;
            label.fontStyle = FontStyles.Bold;
            label.alignment = TextAlignmentOptions.Center;
            label.color = Color.white;
            label.enabled = false;
            ranks[slot] = label;
        }

        void ApplyRank(int slot, int rank)
        {
            if (rank == displayedRank[slot]) return;
            displayedRank[slot] = rank;
            ranks[slot].enabled = rank > 0;
            if (rank > 0) ranks[slot].text = "#" + rank;
            Paint(faces[slot], rank == 1 ? Gold : rank == 2 ? new Color(.52f,.68f,.85f) :
                rank == 3 ? new Color(.72f,.35f,.22f) : Blue);
        }

        MeshRenderer Cube(string name, Transform parent, Vector3 position, Vector3 scale, Color color)
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = name;
            cube.transform.SetParent(parent, false);
            cube.transform.localPosition = position;
            cube.transform.localScale = scale;
            var collider = cube.GetComponent<Collider>();
            collider.enabled = false;
            Destroy(collider);
            var renderer = cube.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            Paint(renderer, color);
            return renderer;
        }

        void Paint(Renderer renderer, Color color)
        {
            paint.SetColor(BaseColor, color);
            paint.SetColor(LegacyColor, color);
            renderer.SetPropertyBlock(paint);
        }

        void OnDestroy()
        {
            if (material != null) Destroy(material);
        }
    }
}
