using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public static partial class ValidateOnboardingBattle
{
    private static void VerifyBattleGuidePolish()
    {
        int before = checks;
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        CreateBattleScene();
        VerifyStableHeaders();
        VerifyShortHitReactions();
        VerifyBottleLanding();
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        CreateBattleScene();
        VerifyBookRewardCards();
        File.WriteAllText(Path.Combine(output, "battle-guide-polish-check.json"), "{\"passed\":true,\"checks\":" + (checks - before)
            + ",\"liveAccountActions\":false}");
    }

    private static void VerifyStableHeaders()
    {
        BattleActorAnimation spider = Actor("MinorSpider", false, new Vector2(100, 100));
        IdleAdventureActorView view = spider.gameObject.AddComponent<IdleAdventureActorView>();
        RectTransform labels = new GameObject("Stable spider labels", typeof(RectTransform)).GetComponent<RectTransform>();
        labels.SetParent(field, false);
        RectTransform actorRoot = (RectTransform)spider.transform;
        Set(view, "actorRoot", actorRoot);
        Set(view, "battleAnimation", spider);
        Set(view, "headerBodyHeight", spider.BodyHeight);
        Set(view, "labelsAnchor", labels);
        BattleAnimationSequence idle = spider.Resolve(BattleAnimationAction.Idle, null, 0);
        for (int frame = 0; frame < idle.FrameCount; frame++)
        {
            Invoke(spider, "Sample", BattleActorAnimation.SourceTime(idle, frame) + .000001f);
            Invoke(view, "LateUpdate");
            Check(Vector3.Distance(labels.position, actorRoot.position) < .001f, "Spider idle frame keeps HP and buffs fixed: " + frame);
        }
        actorRoot.anchoredPosition += new Vector2(70, -30);
        Invoke(view, "LateUpdate");
        Check(Vector3.Distance(labels.position, actorRoot.position) < .001f, "Header still follows real actor movement.");
        actorRoot.gameObject.SetActive(false);
        Invoke(view, "LateUpdate");
        Check(!labels.gameObject.activeSelf, "Hidden enemy also hides its header.");
    }

    private static void VerifyShortHitReactions()
    {
        foreach (string key in new[] { "MinorWolf", "MinorStone" })
        {
            BattleActorAnimation enemy = Actor(key, false, new Vector2(250, 0));
            enemy.ReceiveImpact(0, null, Vector2.left, true, 0);
            BattleAnimationSequence hit = Get<BattleAnimationSequence>(enemy, "sequence");
            float speed = (float)Invoke(enemy, "HitPlaybackSpeed");
            float remaining = (hit.Duration - BattleActorAnimation.SourceTime(hit, hit.DefenseFrame)) / speed;
            Check(remaining >= .7f && remaining <= .85f, key + " contact-to-rest lasts 0.7–0.85 seconds.");
            float elapsed = Get<float>(enemy, "elapsed") + speed * .2f;
            Set(enemy, "elapsed", elapsed);
            for (int repeat = 0; repeat < 12; repeat++) enemy.ReceiveImpact(repeat, null, Vector2.left, true, .1f);
            Check(Mathf.Approximately(Get<float>(enemy, "elapsed"), elapsed) && !enemy.HitStopped,
                key + " repeated impacts neither reset nor freeze its reaction.");
            for (int frame = hit.DefenseFrame; frame < hit.FrameCount; frame++)
                Check(hit.frames[frame] != null, key + " keeps each authored recoil/recovery frame.");
            enemy.gameObject.SetActive(false);
        }
    }

    private static void VerifyBottleLanding()
    {
        BattleActorAnimation alchemist = Actor("Alchemist", true, new Vector2(-500, 0));
        BattleAnimationSequence bottle = Load("Characters/Alchemist/Alchemist_NormalAttack_01/Alchemist_NormalAttack_01");
        BattleActionEffects effects = alchemist.GetComponent<BattleActionEffects>();
        foreach (string key in new[] { "MinorSpider", "MinorWolf", "MinorStone", "Elite02" })
        {
            BattleActorAnimation enemy = Actor(key, false, new Vector2(350, 0));
            effects.Begin(alchemist, bottle, enemy, new[] { alchemist }, new[] { enemy }, 0, new[] { enemy });
            Check(Instances(effects).Count == 2, "Bottle and explosion both instantiate: " + key);
            Vector2? previous = null;
            foreach (object instance in Instances(effects))
            {
                Vector2 destination = (Vector2)Invoke(effects, "Destination", instance);
                Vector2 sole = field.InverseTransformPoint((Vector3)Invoke(enemy, "GroundFootPosition"));
                Check(Mathf.Abs(destination.x - sole.x) < .01f
                    && Mathf.Abs(destination.y - sole.y - enemy.BodyHeight * .08f) < .01f,
                    "Bottle hits feet/lower legs independent of torso height: " + key);
                if (previous.HasValue) Check(Vector2.Distance(previous.Value, destination) < .001f, "Explosion matches projectile destination: " + key);
                previous = destination;
            }
            effects.Sample(bottle.effects[0].contactFrame);
            Capture("bottle-feet-" + key);
            effects.Clear();
            enemy.gameObject.SetActive(false);
        }
    }

    private static void VerifyBookRewardCards()
    {
        RectTransform panel = new GameObject("Book preview", typeof(RectTransform)).GetComponent<RectTransform>();
        panel.SetParent(field, false);
        panel.sizeDelta = new Vector2(1920, 1080);
        IdleAdventureStartPreviewLayout layout = panel.gameObject.AddComponent<IdleAdventureStartPreviewLayout>();
        Invoke(layout, "BuildLayout", panel);
        Invoke(layout, "EnsurePreviewIcons");
        layout.SetRewards(null, null);
        Check((bool)Invoke(layout, "TryApplyBookSkin", panel), "Actual authored formation book skin loads.");
        var rewards = new[]
        {
            new IdleAdventureRewardItemResponse { item_key = "gold", display_name = "金币", quantity = 50 },
            new IdleAdventureRewardItemResponse { item_key = "diamond", display_name = "彩墨", quantity = 5 }
        };
        foreach (Vector2 size in new[] { new Vector2(1920, 1080), new Vector2(1280, 720), new Vector2(1600, 1000) })
        {
            panel.sizeDelta = size;
            for (int repeat = 0; repeat < 3; repeat++)
            {
                layout.SetRewards(rewards, null);
                Canvas.ForceUpdateCanvases();
                Image[] slots = Get<Image[]>(layout, "rewardSlots");
                for (int index = 0; index < 2; index++)
                    Check(slots[index].enabled && slots[index].color.a > .99f && slots[index].sprite != null
                        && slots[index].sprite.name.StartsWith(index == 0 ? "RewardGold" : "RewardInk", StringComparison.Ordinal),
                        "Authored reward quality/card frame survives refresh: " + size + "/" + index);
            }
        }
        panel.sizeDelta = new Vector2(1920, 1080);
        Capture("book-reward-cards");
    }

    private static void VerifyRecipientBuffs(IdleAdventureModeController controller, List<IdleAdventureCombatant> party)
    {
        foreach (IdleAdventureCombatant member in party) member.ReplaceBuffs(null);
        IdleAdventureBattleActionResponse action = JsonUtility.FromJson<IdleAdventureBattleActionResponse>(
            "{\"actor_runtime_id\":\"F0\",\"effect_type\":\"BUFF\",\"action_type\":\"SKILL\",\"targets\":[],\"applied_buffs\":["
            + "{\"buff_key\":\"battle_focus\",\"source\":\"CHARACTER_SKILL\",\"category\":\"BENEFIT\",\"effect_type\":\"ALL_DAMAGE\","
            + "\"effect_value\":0.15,\"duration_unit\":\"TARGET_ACTION\",\"remaining_actions\":3,\"buff_instance_id\":\"SKILL:F0:battle_focus:F0\","
            + "\"source_runtime_id\":\"F0\",\"source_skill_id\":16703,\"target_runtime_id\":\"F0\",\"target_scope\":\"SELF\"}]}");
        IdleAdventureCombatant[] recipients = (IdleAdventureCombatant[])Invoke(controller, "ResolveBackendActionTargets", action, false);
        Check(recipients.Length == 1 && recipients[0] == party[0], "First self-buff resolves authoritative applied-buff recipient even without HP targets.");
        BattleActionImpactGate gate = new BattleActionImpactGate(1);
        Check(gate.TryCommit(0, () => Invoke(controller, "ApplyBackendActionResults", action)), "First buff commits at its impact.");
        Check(party[0].ActiveBuffs.Count == 1 && party[1].ActiveBuffs.Count == 0 && party[0].ActiveBuffs[0].DisplayCount == 3,
            "First cast displays buff immediately and only on the actual recipient.");
        Check(party[0].ActiveBuffs[0].InstanceId == action.applied_buffs[0].buff_instance_id,
            "Buff identity survives combatant cloning.");
        Invoke(controller, "ApplyBackendActionResults", action);
        Check(party[0].ActiveBuffs.Count == 1, "Repeated response does not duplicate the same buff instance.");
        action.applied_buffs[0].buff_instance_id = "SKILL:F1:battle_focus:F0";
        action.applied_buffs[0].source_runtime_id = "F1";
        action.applied_buffs[0].source_skill_id = 16717;
        Invoke(controller, "ApplyBackendActionResults", action);
        Check(party[0].ActiveBuffs.Count == 2, "Alchemist and warhammer retain separate authoritative buff instances.");
        VerifyCleanBuffArtwork(party[0]);
        action.applied_buffs[0].target_runtime_id = "F2";
        Invoke(controller, "ApplyBackendActionResults", action);
        Check(party[2].ActiveBuffs.Count == 0, "Explicit buff metadata cannot revive a defeated recipient.");
        action.applied_buffs[0].target_runtime_id = "UNKNOWN";
        Invoke(controller, "ApplyBackendActionResults", action);
        Check(party[0].ActiveBuffs.Count == 2 && party[1].ActiveBuffs.Count == 0, "Unknown recipient never redirects to caster or another ally.");
    }

    private static void VerifyCleanBuffArtwork(IdleAdventureCombatant combatant)
    {
        var owner = new GameObject("Buff artwork", typeof(RectTransform));
        owner.transform.SetParent(field, false);
        owner.transform.localScale = Vector3.one * 4;
        var view = owner.AddComponent<IdleAdventureActorView>();
        Set(view, "actorRoot", (RectTransform)owner.transform);
        RectTransform row = new GameObject("Buff row", typeof(RectTransform)).GetComponent<RectTransform>();
        row.SetParent(owner.transform, false);
        Image[] backgrounds = new Image[6];
        TextMeshProUGUI[] labels = new TextMeshProUGUI[6];
        for (int index = 0; index < 6; index++)
        {
            backgrounds[index] = new GameObject("Buff " + index, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            backgrounds[index].transform.SetParent(row, false);
            labels[index] = new GameObject("Duration", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            labels[index].transform.SetParent(backgrounds[index].transform, false);
        }
        Set(view, "buffIconRow", row); Set(view, "buffIconBackgrounds", backgrounds); Set(view, "buffIconLabels", labels);
        Invoke(view, "ApplyBuffIcons", combatant);
        Check(Get<Image[]>(view, "buffArtwork")[0].enabled && Get<Image[]>(view, "buffArtwork")[0].sprite.name == "StatUp",
            "Actual full-damage buff uses the clean general benefit icon.");
        Check(Get<TextMeshProUGUI[]>(view, "buffFallbackLabels")[0].text == "", "No text is overprinted across buff artwork.");
        Check(Get<TextMeshProUGUI[]>(view, "buffDirectionLabels")[0].text == "×2" && labels[0].text == "3",
            "Buff stack and duration use their separate badges.");
        Capture("buff-artwork-clean");
        UnityEngine.Object.DestroyImmediate(owner);
    }
}
