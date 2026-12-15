using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class BattleAnimationCatalog : ScriptableObject
{
    [Serializable]
    public sealed class Animation
    {
        public string id;
        public BattleAnimationAction action;
        public string resource;
        public string[] skillKeys;
        public bool archived;
        [NonSerialized] private BattleAnimationSequence cached;
        [NonSerialized] private ContentRequest pending;

        public BattleAnimationSequence Load()
        {
            if (cached == null && pending != null)
            {
                cached = pending.asset as BattleAnimationSequence;   // 后台加载还没完成时，这里会等它完成
                pending = null;
            }
            if (cached == null && !string.IsNullOrEmpty(resource)) cached = GameContent.Load<BattleAnimationSequence>(resource);
            return cached;
        }

        /// <summary>后台异步加载，不占主线程；加载完成前如果就要用，Load() 会直接拿到结果。</summary>
        public void BeginLoad()
        {
            if (cached != null || pending != null || string.IsNullOrEmpty(resource)) return;
            ContentRequest request = GameContent.LoadAsync<BattleAnimationSequence>(resource);
            pending = request;
            request.completed += _ =>
            {
                if (pending != request) return;   // 期间被 Release 或已同步取用
                if (cached == null) cached = request.asset as BattleAnimationSequence;
                pending = null;
            };
        }

        public void Release() { cached = null; pending = null; }
    }

    [Serializable]
    public sealed class Entry
    {
        public string key;
        public string[] keys;
        public bool sourceFacingRight = true;
        public float referenceBodyHeight = 3f;
        public float visualScale = 1f;
        public Vector2 groundShadowSize;
        public Vector2 groundShadowOffset;
        [Range(0f, 1f)] public float groundShadowOpacity;
        public Vector2 offset;
        public Animation[] animations;

        public bool IsBoss => !string.IsNullOrEmpty(key) &&
            (key.StartsWith("Boss", StringComparison.Ordinal) || key.StartsWith("enemy_boss_", StringComparison.Ordinal));

        public bool IsEnemy => IsBoss || !string.IsNullOrEmpty(key) &&
            (key.StartsWith("Elite", StringComparison.Ordinal) || key.StartsWith("Minor", StringComparison.Ordinal));

        public BattleAnimationSequence Resolve(BattleAnimationAction action, string skillKey = null, int variantSeed = 0, bool? enemyTargets = null, int allyCount = 0)
        {
            if (animations == null) return null;
            BattleAnimationSequence exact = ResolveNamed(action, skillKey);
            if (exact != null) return exact;
            int count = 0;
            foreach (Animation animation in animations)
                if (animation != null && !animation.archived && animation.action == action) count++;
            if (count == 0) return null;
            int selected = (int)((uint)variantSeed % count);
            if (enemyTargets.HasValue && count > 1)
            {
                var matchingSequences = new List<BattleAnimationSequence>();
                foreach (Animation animation in animations)
                {
                    if (animation == null || animation.archived || animation.action != action) continue;
                    BattleAnimationSequence sequence = animation.Load();
                    if (sequence != null && sequence.IsValid && sequence.targetsEnemy == enemyTargets.Value)
                        matchingSequences.Add(sequence);
                }
                if (action == BattleAnimationAction.Buff && enemyTargets == false && allyCount > 0 && matchingSequences.Count > 1)
                {
                    bool HasPartyField(BattleAnimationSequence clip) => clip.effects != null &&
                        Array.Exists(clip.effects, binding => binding != null && binding.placement == BattleEffectPlacement.FullPartyGround);
                    int partyIndex = matchingSequences.FindIndex(HasPartyField);
                    if (partyIndex >= 0)
                    {
                        if (allyCount > 1) return matchingSequences[partyIndex];
                        matchingSequences.RemoveAll(HasPartyField);
                    }
                }
                if (matchingSequences.Count != 0)
                    return matchingSequences[(int)((uint)variantSeed % matchingSequences.Count)];
            }
            foreach (Animation animation in animations)
                if (animation != null && !animation.archived && animation.action == action && selected-- == 0) return animation.Load();
            return null;
        }

        public bool HasAction(BattleAnimationAction action)
        {
            return animations != null && Array.Exists(animations, animation => animation != null && !animation.archived && animation.action == action);
        }

        /// <summary>
        /// 在战斗布置时后台加载这个角色的全部动画，避免第一次放某个技能时在战斗中途同步加载而卡一下。
        /// 用异步加载：同步一次性加载一个角色约要几百毫秒，放在开战时会变成开场卡住。
        /// </summary>
        public void Preload()
        {
            if (animations == null) return;
            foreach (Animation animation in animations)
                if (animation != null && !animation.archived) animation.BeginLoad();
        }

        public BattleAnimationSequence ResolveNamed(BattleAnimationAction action, string skillKey)
        {
            string normalizedSkill = Normalize(skillKey);
            if (animations == null || string.IsNullOrEmpty(normalizedSkill)) return null;
            BattleAnimationSequence exact = FindBySkill(action, normalizedSkill);
            if (exact != null) return exact;
            int separator = normalizedSkill.IndexOf('·');
            if (separator <= 0) return null;
            return FindBySkill(action, normalizedSkill.Substring(0, separator))
                ?? FindBySkill(action, normalizedSkill.Substring(separator + 1));
        }

        private BattleAnimationSequence FindBySkill(BattleAnimationAction action, string normalizedSkill)
        {
            foreach (Animation animation in animations)
            {
                if (animation == null || animation.archived || animation.action != action) continue;
                if (Normalize(animation.id) == normalizedSkill || Matches(animation.skillKeys, normalizedSkill)) return animation.Load();
            }
            return null;
        }
    }

    public Entry[] entries;
    private static BattleAnimationCatalog cached;
    public static BattleAnimationCatalog Instance => cached != null ? cached : cached = GameContent.Load<BattleAnimationCatalog>("BattleAnimationCatalog");

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetCache() { cached = null; }

    public static void ReleaseCachedSequences()
    {
        if (cached == null || cached.entries == null) return;
        foreach (Entry entry in cached.entries)
        {
            if (entry == null || entry.animations == null) continue;
            foreach (Animation animation in entry.animations) animation?.Release();
        }
    }

    public static Entry Find(params string[] keys)
    {
        BattleAnimationCatalog catalog = Instance;
        if (catalog == null || catalog.entries == null || keys == null) return null;
        foreach (string candidate in keys)
        {
            string normalized = Normalize(candidate);
            if (string.IsNullOrEmpty(normalized)) continue;
            foreach (Entry entry in catalog.entries)
                if (entry != null && (Normalize(entry.key) == normalized || Matches(entry.keys, normalized))) return entry;
        }
        return null;
    }

    private static bool Matches(string[] keys, string normalized)
    {
        return keys != null && Array.Exists(keys, key => Normalize(key) == normalized);
    }

    private static string Normalize(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return string.Empty;
        string normalized = key.Trim().Replace('\\', '/');
        int separator = normalized.LastIndexOf('/');
        if (separator >= 0) normalized = normalized.Substring(separator + 1);
        foreach (string extension in new[] { ".png", ".asset", ".jpg" })
            if (normalized.EndsWith(extension, StringComparison.OrdinalIgnoreCase)) normalized = normalized.Substring(0, normalized.Length - extension.Length);
        return normalized.ToLowerInvariant();
    }
}
