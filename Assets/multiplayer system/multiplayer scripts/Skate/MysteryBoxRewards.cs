using UnityEngine;

namespace HitBoss.Multiplayer.Skate
{
    public enum MysteryBoxReward { Bomb, Mine, Boost, Spikes, Fireball, Shield }

    [CreateAssetMenu(menuName = "Hit Boss/Mystery Box Rewards")]
    public sealed class MysteryBoxRewards : ScriptableObject
    {
        [Header("Reward percentages — set the total to 100")]
        [Tooltip("Use a total of 100 for percentages. Other totals are normalized; zero disables a reward.")]
        [Range(0f, 100f)] public float bombPercent = 45f;
        [Range(0f, 100f)] public float minePercent = 30f;
        [Range(0f, 100f)] public float boostPercent = 25f;
        [Range(0f, 100f)] public float spikesPercent = 15f;
        [Range(0f, 100f)] public float fireballPercent = 15f;
        [Range(0f, 100f)] public float shieldPercent = 15f;

        public MysteryBoxReward Roll()
        {
            float bomb = Mathf.Max(0f, bombPercent);
            float mine = Mathf.Max(0f, minePercent);
            float boost = Mathf.Max(0f, boostPercent);
            float spikes = Mathf.Max(0f, spikesPercent);
            float fireball = Mathf.Max(0f, fireballPercent);
            float shield = Mathf.Max(0f, shieldPercent);
            float total = bomb + mine + boost + spikes + fireball + shield;
            if (total <= 0f) return MysteryBoxReward.Bomb;
            float value = Random.Range(0f, total);
            if (value < bomb) return MysteryBoxReward.Bomb;
            if (value < bomb + mine) return MysteryBoxReward.Mine;
            if (value < bomb + mine + boost) return MysteryBoxReward.Boost;
            if (value < bomb + mine + boost + spikes) return MysteryBoxReward.Spikes;
            if (value < bomb + mine + boost + spikes + fireball) return MysteryBoxReward.Fireball;
            return MysteryBoxReward.Shield;
        }

        void OnValidate()
        {
            bombPercent = Mathf.Clamp(bombPercent, 0f, 100f);
            minePercent = Mathf.Clamp(minePercent, 0f, 100f);
            boostPercent = Mathf.Clamp(boostPercent, 0f, 100f);
            spikesPercent = Mathf.Clamp(spikesPercent, 0f, 100f);
            fireballPercent = Mathf.Clamp(fireballPercent, 0f, 100f);
            shieldPercent = Mathf.Clamp(shieldPercent, 0f, 100f);
            if (bombPercent + minePercent + boostPercent + spikesPercent + fireballPercent + shieldPercent <= 0f) bombPercent = 100f;
        }
    }
}
