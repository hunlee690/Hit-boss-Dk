using UnityEngine;

namespace HitBoss.Multiplayer
{
    public enum RoundMode : byte { SkateRace, ArenaBattle, TrailSurvival, LastManStanding, SkateFootball }

    // Replace the geometry under this root while keeping these gameplay markers wired.
    public sealed class RoundArena : MonoBehaviour
    {
        public Transform[] starts;
        public Transform[] boxes;
        public Transform[] platforms;
        public Transform ballStart;
        public BoxCollider blueGoal, orangeGoal;
        public GameObject ballVisual;
        public Vector2 halfSize = new Vector2(34, 34);
        public float floorY;
        readonly RaycastHit[] obstacleHits = new RaycastHit[12];

        public Pose StartPose(int slot)
        {
            var point = starts[slot % starts.Length];
            return new Pose(point.position, point.rotation);
        }

        public Bounds PlayArea => new Bounds(transform.position + Vector3.up * floorY,
            new Vector3(halfSize.x * 2, 100, halfSize.y * 2));

        public float Floor => transform.position.y + floorY;
        public Color TeamColor(int team) => team == 0 ? new Color(.2f, .65f, 1) : new Color(1, .23f, .62f);

        internal Vector3 KeepInside(Vector3 position, float inset = 3f)
        {
            Vector3 center = transform.position;
            position.x = Mathf.Clamp(position.x, center.x - halfSize.x + inset, center.x + halfSize.x - inset);
            position.z = Mathf.Clamp(position.z, center.z - halfSize.y + inset, center.z + halfSize.y - inset);
            return position;
        }

        internal float ObstacleDistance(Vector3 from, Vector3 direction, float distance)
        {
            int count = Physics.SphereCastNonAlloc(from, .46f, direction, obstacleHits,
                distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float nearest = distance;
            for (int i = 0; i < count; i++)
            {
                var hit = obstacleHits[i];
                if (hit.normal.y < .53f && hit.collider.transform.IsChildOf(transform))
                    nearest = Mathf.Min(nearest, hit.distance);
            }
            return nearest;
        }

        public static string Title(RoundMode mode)
        {
            switch (mode)
            {
                case RoundMode.ArenaBattle: return "Arena Battle";
                case RoundMode.TrailSurvival: return "Trail Survival";
                case RoundMode.LastManStanding: return "Last Man Standing";
                case RoundMode.SkateFootball: return "Skate Football";
                default: return "Skate Race";
            }
        }
    }
}
