using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class LiveEnemyAnimationValidation
{
    private const string FixturePath = "Docs/怪物动画/后端对应/已返回关卡.json";

    [Serializable]
    private sealed class Fixture
    {
        public Stage[] stages;
    }

    [Serializable]
    private sealed class Stage
    {
        public int stage;
        public Enemy[] slots;
    }

    [Serializable]
    private sealed class Enemy
    {
        public int slot;
        public long enemyId;
        public string key;
        public string model;
        public string icon;
        public string name;
        public string expectedAppearance;
        public Skill[] skills;
    }

    [Serializable]
    private sealed class Skill
    {
        public string key;
        public string name;
        public int action;
        public string expectedSequence;
    }

    [Serializable]
    private sealed class Report
    {
        public bool passed;
        public int stages;
        public int occupiedSlots;
        public int enemyTypes;
        public int identityChecks;
        public int skillChecks;
        public int sequences;
        public int spriteReferences;
        public int effects;
        public string failure;
    }

    [MenuItem("Tools/Battle/Validate Live Backend Enemy Mapping")]
    public static void Run()
    {
        Report report = new Report();
        try
        {
            Fixture fixture = JsonUtility.FromJson<Fixture>(File.ReadAllText(FixturePath));
            Require(fixture?.stages != null && fixture.stages.Length > 0, "No captured API stages");
            var enemyTypes = new HashSet<string>();
            var validatedSequences = new HashSet<BattleAnimationSequence>();
            var aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (BattleAnimationCatalog.Entry entry in BattleAnimationCatalog.Instance.entries)
            {
                if (entry == null || !entry.IsEnemy) continue;
                foreach (string alias in entry.keys ?? Array.Empty<string>())
                {
                    Require(!aliases.TryGetValue(alias, out string existing) || existing == entry.key,
                        "Enemy alias conflict: " + alias);
                    aliases[alias] = entry.key;
                }
            }
            foreach (Stage stage in fixture.stages)
            {
                report.stages++;
                foreach (Enemy enemy in stage.slots)
                {
                    string context = "Stage " + stage.stage + ", slot " + enemy.slot + ": " + enemy.name;
                    BattleAnimationCatalog.Entry entry = null;
                    foreach (string identity in new[] { enemy.model, enemy.key, enemy.icon, enemy.name, enemy.enemyId.ToString() })
                    {
                        entry = BattleAnimationCatalog.Find(identity);
                        Require(entry != null && entry.IsEnemy && entry.key == enemy.expectedAppearance,
                            context + " failed direct mapping: " + identity);
                        report.identityChecks++;
                    }
                    report.occupiedSlots++;
                    if (enemyTypes.Add(entry.key))
                    {
                        Require(!entry.HasAction(BattleAnimationAction.Move), context + " must preserve travel timing");
                        foreach (BattleAnimationAction action in new[] { BattleAnimationAction.Idle, BattleAnimationAction.NormalAttack,
                            BattleAnimationAction.Hit, BattleAnimationAction.Death })
                            ValidateSequence(entry.Resolve(action), validatedSequences, report, context + "/" + action);
                        if (entry.key.StartsWith("Minor", StringComparison.Ordinal))
                            Require(!entry.HasAction(BattleAnimationAction.SkillAttack), context + " must not enable minor skills");
                    }
                    foreach (Skill skill in enemy.skills ?? Array.Empty<Skill>())
                    {
                        foreach (string identity in new[] { skill.key, skill.name })
                        {
                            BattleAnimationSequence clip = entry.Resolve((BattleAnimationAction)skill.action, identity, 0, true);
                            Require(clip != null && clip.sequenceId == skill.expectedSequence, context + " incorrect skill: " + identity);
                            ValidateSequence(clip, validatedSequences, report, context + "/" + identity);
                            report.skillChecks++;
                        }
                    }
                }
            }
            report.enemyTypes = enemyTypes.Count;
            report.passed = true;
            Debug.Log("Live enemy animation mapping passed: " + report.enemyTypes + " enemies across " + report.stages + " stages.");
        }
        catch (Exception exception)
        {
            report.failure = exception.ToString();
            Debug.LogError(report.failure);
        }
        Directory.CreateDirectory("Builds/EnemyAnimationMapping");
        File.WriteAllText("Builds/EnemyAnimationMapping/unity-validation.json", JsonUtility.ToJson(report, true));
        if (Application.isBatchMode) EditorApplication.Exit(report.passed ? 0 : 1);
    }

    private static void ValidateSequence(BattleAnimationSequence sequence, HashSet<BattleAnimationSequence> validated, Report report, string context)
    {
        Require(sequence != null && sequence.IsValid, context + " has no valid animation");
        if (!validated.Add(sequence)) return;
        foreach (Sprite frame in sequence.frames)
        {
            Require(frame != null, context + " has a missing frame");
            report.spriteReferences++;
        }
        report.sequences++;
        foreach (BattleEffectBinding binding in sequence.effects ?? Array.Empty<BattleEffectBinding>())
        {
            Require(binding?.effect != null && binding.effect.sequence != null, context + " has a missing effect");
            report.effects++;
            ValidateSequence(binding.effect.sequence, validated, report, context + "/effect");
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
