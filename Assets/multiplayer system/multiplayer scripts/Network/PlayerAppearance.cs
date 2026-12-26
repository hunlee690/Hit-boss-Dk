using UnityEngine;

namespace HitBoss.Multiplayer
{
    public sealed class PlayerAppearance : MonoBehaviour
    {
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int LegacyColor = Shader.PropertyToID("_Color");
        public PlayerController movement;
        public PlayerCustomizationManager.CategoryData head, body, bag, skates;
        GameObject[] equippedSkates;
        NetworkPlayer networkPlayer;
        public Color BodyTint { get; private set; } = Color.white;

        public void Apply(NetworkLoadout value)
        {
            if (!value.initialized) return;
            ApplyCategory(head, value.head);
            BodyTint = ReadBodyTint(ApplyCategory(body, value.body));
            ApplyCategory(bag, value.bag);
            int skateIndex = value.skates;
            if (skates?.items != null && (skateIndex < 0 || skateIndex >= skates.items.Length))
            {
                skateIndex = System.Array.FindIndex(skates.items, item => item != null && item.equippedByDefault);
                if (skateIndex < 0 && skates.items.Length > 0) skateIndex = 0;
            }
            var selected = ApplyCategory(skates, skateIndex);
            equippedSkates = selected;
            movement.SetCustomizationSkatePreview(null, false);
            movement.SetEquippedSkate(selected);
        }

        static Color ReadBodyTint(GameObject[] selected)
        {
            if (selected != null)
                foreach (var item in selected)
                {
                    if (item == null) continue;
                    var renderer = item.GetComponentInChildren<Renderer>(true);
                    var material = renderer != null ? renderer.sharedMaterial : null;
                    if (material == null) continue;
                    if (material.HasProperty(BaseColor)) return material.GetColor(BaseColor);
                    if (material.HasProperty(LegacyColor)) return material.GetColor(LegacyColor);
                }
            return Color.white;
        }

        void Start()
        {
            networkPlayer = GetComponent<NetworkPlayer>();
            if (networkPlayer != null && networkPlayer.IsSpawned) Apply(networkPlayer.Loadout.Value);
        }
        void LateUpdate()
        {
            if (networkPlayer == null || !networkPlayer.IsSpawned || !movement.IsSkateMode || equippedSkates == null) return;
            var combat = GetComponent<Skate.SkateCombat>();
            if (combat != null && (combat.HasFinishedRace || combat.Finished.Value)) return;
            foreach (var item in equippedSkates)
                if (item != null && !item.activeInHierarchy) { movement.SetEquippedSkate(equippedSkates); break; }
        }
        public NetworkLoadout RandomLoadout()
        {
            return new NetworkLoadout
            {
                initialized = true,
                head = RandomIndex(head),
                body = RandomIndex(body),
                bag = RandomIndex(bag),
                skates = RandomIndex(skates)
            };
        }
        static int RandomIndex(PlayerCustomizationManager.CategoryData category)
        {
            return category?.items != null && category.items.Length > 0
                ? Random.Range(0, category.items.Length)
                : -1;
        }
        static GameObject[] ApplyCategory(PlayerCustomizationManager.CategoryData category, int index)
        {
            if (category?.items == null) return null;
            int fallback = -1;
            for (int i = 0; i < category.items.Length; i++) if (category.items[i].equippedByDefault) { fallback = i; break; }
            if (fallback < 0 && !category.allowNone && category.items.Length > 0) fallback = 0;
            if (index < 0 || index >= category.items.Length) index = fallback;
            GameObject[] selected = index >= 0 ? category.items[index].objectsToEnable : null;
            foreach (var item in category.items)
                foreach (var obj in item.objectsToEnable ?? System.Array.Empty<GameObject>())
                    if (obj != null) obj.SetActive(selected != null && System.Array.IndexOf(selected, obj) >= 0);
            return selected;
        }
    }
}
