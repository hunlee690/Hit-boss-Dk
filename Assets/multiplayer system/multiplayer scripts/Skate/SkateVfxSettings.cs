using UnityEngine;

namespace HitBoss.Multiplayer.Skate
{
    [CreateAssetMenu(menuName = "Hit Boss/Skate VFX Settings")]
    public sealed class SkateVfxSettings : ScriptableObject
    {
        [System.Serializable]
        public sealed class Effect
        {
            public GameObject prefab;
            [Min(.01f)] public float scale = 1f;
            [Min(.1f)] public float lifetime = 2f;
        }

        public Effect hit = new Effect(), knockout = new Effect(), fall = new Effect();
        public Effect bombBlast = new Effect(), mineBlast = new Effect();
        public Texture2D blastSmokeTexture;
        public Effect pickup = new Effect(), recovery = new Effect();
        public Effect slide = new Effect(), boost = new Effect();
    }
}
