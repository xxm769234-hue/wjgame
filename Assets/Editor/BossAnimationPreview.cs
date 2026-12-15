using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

public sealed class BossAnimationPreview : EditorWindow
{
    private static readonly string[] BossKeys = { "enemy_boss_staff_mage", "enemy_boss_whale", "enemy_boss_dragon" };
    private static readonly string[] BossNames =
    {
        "持杖法师 · enemy_boss_staff_mage", "鲸鱼 · enemy_boss_whale", "龙 · enemy_boss_dragon"
    };
    private int bossIndex;
    private int actionIndex;
    private float time;
    private bool playing;
    private double lastUpdate;

    [MenuItem("Tools/Battle/Preview Boss Animations")]
    private static void Open()
    {
        GetWindow<BossAnimationPreview>("Boss 动画预览").minSize = new Vector2(520, 330);
    }

    private void OnEnable() { EditorApplication.update += Tick; }
    private void OnDisable() { EditorApplication.update -= Tick; }

    private void Tick()
    {
        if (!playing) return;
        double now = EditorApplication.timeSinceStartup;
        time += (float)(now - lastUpdate);
        lastUpdate = now;
        Repaint();
    }

    private void OnGUI()
    {
        int selectedBoss = EditorGUILayout.Popup("Boss", bossIndex, BossNames);
        if (selectedBoss != bossIndex)
        {
            bossIndex = selectedBoss;
            actionIndex = 0;
            time = 0f;
        }
        var entry = BattleActorAnimation.FindEnemyEntry(BossKeys[bossIndex]);
        if (entry == null || entry.key != BossKeys[bossIndex])
        {
            EditorGUILayout.HelpBox("等待 Unity 导入 Boss 动画目录。", MessageType.Info);
            return;
        }
        var animations = entry.animations;
        int selectedAction = EditorGUILayout.Popup("动作", actionIndex, animations.Select(AnimationLabel).ToArray());
        if (selectedAction != actionIndex)
        {
            actionIndex = selectedAction;
            time = 0f;
        }
        BattleAnimationSequence sequence = animations[actionIndex].Load();
        if (sequence == null || !sequence.IsValid)
        {
            EditorGUILayout.HelpBox("动画资源无法加载。", MessageType.Error);
            return;
        }
        if (time >= sequence.Duration)
        {
            if (sequence.loop) time %= sequence.Duration;
            else
            {
                time = sequence.Duration;
                playing = false;
            }
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button(playing ? "暂停" : "播放", GUILayout.Width(70)))
            {
                playing = !playing;
                if (time >= sequence.Duration) time = 0;
                lastUpdate = EditorApplication.timeSinceStartup;
            }
            if (GUILayout.Button("从头播放", GUILayout.Width(85)))
            {
                time = 0;
                playing = true;
                lastUpdate = EditorApplication.timeSinceStartup;
            }
            float position = GUILayout.HorizontalSlider(time, 0f, sequence.Duration);
            if (!Mathf.Approximately(position, time))
            {
                time = position;
                playing = false;
            }
        }
        int frame = BattleActorAnimation.FrameIndex(sequence, time);
        string impact = sequence.impactFrames == null || sequence.impactFrames.Length == 0
            ? "" : "   命中帧 " + string.Join("、", sequence.impactFrames.Select(index => index + 1));
        EditorGUILayout.LabelField($"第 {frame + 1}/{sequence.FrameCount} 帧   {time:0.00}/{sequence.Duration:0.00} 秒" + impact);
        Rect viewer = GUILayoutUtility.GetRect(100, 100, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
        if (Event.current.type != EventType.Repaint) return;
        EditorGUI.DrawRect(viewer, new Color(.16f, .19f, .25f));
        GUI.BeginClip(viewer);
        float scale = Mathf.Min(viewer.width / 950f, viewer.height / 520f);
        var feet = new Vector2(viewer.width * .69f, viewer.height * .81f);
        EditorGUI.DrawRect(new Rect(0, feet.y, viewer.width, 1), new Color(.35f, .41f, .49f));
        DrawSprite(sequence.frames[frame], feet, scale);
        foreach (BattleEffectBinding binding in sequence.effects ?? Array.Empty<BattleEffectBinding>())
        {
            if (binding?.effect == null || !binding.effect.IsValid || frame < binding.startFrame || frame >= binding.endFrame) continue;
            var effect = binding.effect;
            float beforeContact = Mathf.InverseLerp(binding.startFrame, binding.contactFrame, frame);
            float afterContact = Mathf.InverseLerp(binding.contactFrame, binding.endFrame, frame);
            float effectFrame = frame < binding.contactFrame
                ? Mathf.Lerp(binding.firstEffectFrame, binding.contactEffectFrame, beforeContact)
                : Mathf.Lerp(binding.contactEffectFrame, effect.sequence.FrameCount - 1, afterContact);
            var destination = new Vector2(viewer.width * .28f, feet.y - 140 * scale);
            if (binding.placement == BattleEffectPlacement.Projectile)
                destination = Vector2.Lerp(feet + new Vector2(-115, -185) * scale, destination,
                    Mathf.InverseLerp(binding.launchFrame, binding.contactFrame, frame));
            DrawSprite(effect.sequence.frames[Mathf.FloorToInt(effectFrame)], destination,
                scale * binding.width / effect.referenceWidth);
        }
        GUI.EndClip();
    }

    private static string AnimationLabel(BattleAnimationCatalog.Animation animation)
    {
        switch (animation.action)
        {
            case BattleAnimationAction.Idle: return "待机";
            case BattleAnimationAction.Hit: return "受击";
            case BattleAnimationAction.Death: return "死亡";
            case BattleAnimationAction.NormalAttack: return "普攻 · " + animation.skillKeys[0];
            default: return animation.skillKeys[0];
        }
    }

    private static void DrawSprite(Sprite sprite, Vector2 origin, float scale)
    {
        if (sprite == null) return;
        Texture2D texture = sprite.texture;
        Rect source = sprite.textureRect;
        var coordinates = new Rect(source.x / texture.width, source.y / texture.height,
            source.width / texture.width, source.height / texture.height);
        var rect = new Rect(origin.x - sprite.pivot.x * scale, origin.y - (source.height - sprite.pivot.y) * scale,
            source.width * scale, source.height * scale);
        GUI.DrawTextureWithTexCoords(rect, texture, coordinates);
    }

    [MenuItem("Tools/Battle/Validate Boss Animations")]
    public static void Validate()
    {
        int actionCount = 0;
        int frameCount = 0;
        foreach (string key in BossKeys)
        {
            var entry = BattleActorAnimation.FindEnemyEntry(key);
            Require(entry != null && entry.key == key && entry.IsEnemy, key);
            Require(entry.HasAction(BattleAnimationAction.Idle) && entry.HasAction(BattleAnimationAction.Hit)
                && entry.HasAction(BattleAnimationAction.Death) && entry.HasAction(BattleAnimationAction.NormalAttack), key + " 基础动作");
            foreach (string alias in entry.keys) Require(BattleActorAnimation.FindEnemyEntry(alias) == entry, alias);
            foreach (var animation in entry.animations)
            {
                BattleAnimationSequence clip = animation.Load();
                Require(clip != null && clip.IsValid && clip.action == animation.action, animation.id);
                Require(clip.loop == (clip.action == BattleAnimationAction.Idle) && clip.Duration > 0, animation.id + " 时长");
                Require(clip.frames.All(frame => frame != null && frame.rect.width > 0 && frame.rect.height > 0), animation.id + " 动画帧");
                if (animation.skillKeys.Length > 0)
                {
                    foreach (string skill in animation.skillKeys)
                        Require(entry.Resolve(clip.action, skill) == clip, skill);
                    Require(clip.impactFrames.Length > 0 && clip.impactFrames.All(frame => frame >= 0 && frame < clip.FrameCount), animation.id + " 命中帧");
                    Require(clip.effects.Length > 0, animation.id + " 特效");
                    foreach (var binding in clip.effects)
                    {
                        Require(binding.effect != null && binding.effect.IsValid
                            && binding.effect.sequence.frames.All(frame => frame != null), animation.id + " 特效帧");
                        Require(binding.contactFrame == clip.impactFrames[binding.impactIndex]
                            && binding.startFrame <= binding.contactFrame && binding.endFrame <= clip.FrameCount, animation.id + " 特效时序");
                        frameCount += binding.effect.sequence.FrameCount;
                    }
                }
                actionCount++;
                frameCount += clip.FrameCount;
            }
        }
        Require(BattleActorAnimation.FindEnemyEntry("purple_mage").key == "Elite04", "紫袍法师原映射");
        Require(BattleActorAnimation.FindEnemyEntry("enemy_fire_raider").key == "Elite01", "烈焰掠夺者原映射");
        Require(BattleActorAnimation.FindEnemyEntry("暗影殿主").key == BossKeys[0], "暗影殿主持杖模型");
        Require(BattleAnimationCatalog.Find(BossKeys[1]).Resolve(BattleAnimationAction.SkillAttack, "星渊重压")?.sequenceId
            == "enemy_boss_whale_AbyssPressure", "鲸鱼星渊重压");
        Debug.Log($"Boss 动画校验通过 · {BossKeys.Length} 个 Boss · {actionCount} 个动作 · {frameCount} 个主体和特效帧");
    }

    private static void Require(bool valid, string context)
    {
        if (!valid) throw new InvalidOperationException("Boss 动画校验失败 · " + context);
    }
}
