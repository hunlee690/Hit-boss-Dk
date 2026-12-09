using UnityEngine;

namespace HitBoss.Multiplayer.Skate
{
    public sealed class SkateShieldVisual : MonoBehaviour
    {
        SkateCombat owner;
        GameObject bubble;

        public void Bind(SkateCombat combat, GameObject prefab)
        {
            owner = combat;
            if (prefab == null) return;
            bubble = Instantiate(prefab, combat.Player.movement.transform, false);
            bubble.SetActive(false);
        }

        void LateUpdate()
        {
            if (bubble == null || owner == null) return;
            bool visible = owner.IsSpawned && owner.Shielded && !owner.HasFinishedRace && !owner.Finished.Value;
            if (bubble.activeSelf != visible) bubble.SetActive(visible);
        }

        void OnDestroy() { if (bubble != null) Destroy(bubble); }
    }
}
