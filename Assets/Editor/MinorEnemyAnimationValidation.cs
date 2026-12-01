using System;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class MinorEnemyAnimationValidation
{
    [Serializable]
    private sealed class Report
    {
        public bool passed;
        public int sequences;
        public int spriteReferences;
        public int attacks;
        public int aliases;
        public string failure;
    }

    [MenuItem("Tools/Battle/Validate Minor Enemy Animations")]
    public static void Run()
    {
        var report = new Report();
        try
        {
            var keys = new[] { "MinorStone", "MinorSpider", "MinorWolf", "MinorMoth" };
            foreach (string key in keys)
            {
                BattleAnimationCatalog.Entry entry = BattleAnimationCatalog.Find(key);
                Require(entry != null && entry.IsEnemy, key + " has no enemy catalog entry");
                Require(entry.HasAction(BattleAnimationAction.Idle), key + " has no idle");
                Require(entry.HasAction(BattleAnimationAction.NormalAttack), key + " has no normal attack");
                Require(!entry.HasAction(BattleAnimationAction.SkillAttack), key + " must not import skills");
                Require(!entry.HasAction(BattleAnimationAction.Move), key + " must preserve the existing travel timing");
                foreach (string alias in entry.keys)
                {
                    Require(BattleAnimationCatalog.Find(alias) == entry, "Conflicting alias: " + alias);
                    report.aliases++;
                }
                foreach (BattleAnimationCatalog.Animation animation in entry.animations)
                {
                    BattleAnimationSequence sequence = animation.Load();
                    Require(sequence != null && sequence.IsValid, animation.id + " cannot load");
                    Require(sequence.Duration > 0f, animation.id + " has invalid duration");
                    Require(sequence.action == animation.action, animation.id + " action mismatch");
                    if (sequence.action == BattleAnimationAction.Hit)
                    {
                        if (sequence.sequenceId == "MinorStone_Hit")
                        {
                            for (int frame = 0; frame <= sequence.ReleaseFrame; frame++)
                                Require(Mathf.Abs(BattleActorAnimation.SourceTime(sequence, frame) - frame / sequence.frameRate) < .0001f,
                                    animation.id + " must keep the initial recoil at source speed");
                            Require(Mathf.Abs(sequence.Duration - BattleActorAnimation.SourceTime(sequence, sequence.ReleaseFrame) - .30f) < .0001f,
                                animation.id + " recovery must last 0.30 seconds");
                        }
                        else Require(Mathf.Abs(sequence.Duration - sequence.NaturalDuration) < 0.0001f, animation.id + " must keep source hit timing");
                    }
                    foreach (Sprite frame in sequence.frames)
                    {
                        Require(frame != null, animation.id + " has a missing sprite");
                        Require(frame.rect.width > 0f && frame.rect.height > 0f, animation.id + " has an empty sprite rect");
                        report.spriteReferences++;
                    }
                    if (sequence.frameTimes != null && sequence.frameTimes.Length > 0)
                    {
                        Require(sequence.frameTimes.Length == sequence.FrameCount, animation.id + " frame times mismatch");
                        Require(Mathf.Approximately(sequence.frameTimes[0], 0f), animation.id + " must start at zero");
                        for (int index = 1; index < sequence.FrameCount; index++)
                            Require(sequence.frameTimes[index] > sequence.frameTimes[index - 1], animation.id + " frame times not increasing");
                        Require(sequence.frameTimes[sequence.FrameCount - 1] < sequence.Duration, animation.id + " last frame cannot display");
                    }
                    if (sequence.action == BattleAnimationAction.NormalAttack)
                    {
                        if (sequence.sequenceId == "MinorSpider_NormalAttack")
                            Require(sequence.drawInFrontOfTarget, "Spider normal attack must render in front of its target");
                        Require(sequence.impactFrames != null && sequence.impactFrames.Length == 1, animation.id + " must have one normal hit");
                        int impact = sequence.impactFrames[0];
                        Require(impact >= 0 && impact < sequence.FrameCount, animation.id + " impact out of range");
                        Require(sequence.impactFeedback != null && sequence.impactFeedback.Length == 1 && sequence.impactFeedback[0] != null,
                            animation.id + " has no impact feedback");
                        report.attacks++;
                    }
                    foreach (BattleEffectBinding binding in sequence.effects ?? Array.Empty<BattleEffectBinding>())
                    {
                        Require(binding != null && binding.effect != null, animation.id + " has a missing effect definition");
                        BattleEffectDefinition effect = binding.effect;
                        Require(effect.sequence != null && effect.sequence.IsValid, animation.id + " has a missing effect sequence");
                        Require(effect.frameAnchors != null && effect.frameAnchors.Length == effect.sequence.FrameCount,
                            animation.id + " effect anchors mismatch: " + (effect.frameAnchors?.Length ?? 0) + "/" + effect.sequence.FrameCount);
                        foreach (Sprite frame in effect.sequence.frames)
                            Require(frame != null, animation.id + " has a missing effect sprite");
                    }
                    report.sequences++;
                }
            }
            BattleAnimationCatalog.Entry moth = BattleAnimationCatalog.Find("MinorMoth");
            Require(BattleAnimationCatalog.Find("16101")?.key == "MinorSpider", "Enemy 16101 must use the spider");
            Require(BattleAnimationCatalog.Find("16102")?.key == "MinorWolf", "Enemy 16102 must use the wolf");
            Require(BattleAnimationCatalog.Find("16103")?.key == "MinorStone", "Enemy 16103 must use the stone monster");
            Require(moth.HasAction(BattleAnimationAction.Hit) && moth.HasAction(BattleAnimationAction.Death)
                && moth.HasAction(BattleAnimationAction.Effect), "Moth supplied animations must be available");
            Require(report.sequences == 23 && report.attacks == 4, "Unexpected imported animation count");
            report.passed = true;
            Debug.Log("Minor enemy animation validation passed: " + report.sequences + " sequences, " + report.spriteReferences + " sprites.");
        }
        catch (Exception exception)
        {
            report.failure = exception.ToString();
            Debug.LogError(report.failure);
        }
        Directory.CreateDirectory("Builds/MinorEnemyImport");
        File.WriteAllText("Builds/MinorEnemyImport/unity-validation.json", JsonUtility.ToJson(report, true));
        if (Application.isBatchMode) EditorApplication.Exit(report.passed ? 0 : 1);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
