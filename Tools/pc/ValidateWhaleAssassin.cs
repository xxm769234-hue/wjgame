using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public partial class SummonBossValidationRunner
{
    private void VerifyWhaleBeamAndBackstab(RectTransform root, Camera camera)
    {
        var field = new GameObject("Battlefield", typeof(RectTransform)).GetComponent<RectTransform>();
        field.SetParent(root, false); field.anchorMin = Vector2.zero; field.anchorMax = Vector2.one; field.offsetMin = field.offsetMax = Vector2.zero;
        var owner = new GameObject("Whale and backstab offline fixture"); owner.SetActive(false);
        var controller = owner.AddComponent<IdleAdventureModeController>();
        var controllerType = typeof(IdleAdventureModeController);
        var buildSlots = controllerType.GetMethod("BuildPartySlots", Flags);
        var refresh = controllerType.GetMethod("RefreshPartyViews", Flags);
        buildSlots.Invoke(controller, new object[] { field, false });
        buildSlots.Invoke(controller, new object[] { field, true });
        var enemies = (List<IdleAdventureCombatant>)controllerType.GetField("enemies", Flags).GetValue(controller);
        var friends = (List<IdleAdventureCombatant>)controllerType.GetField("friendly", Flags)?.GetValue(controller);
        // The fixture owns its local party data; no backend request is performed.
        friends = new List<IdleAdventureCombatant>();
        var enemyViews = (IdleAdventureActorView[])controllerType.GetField("enemyViews", Flags).GetValue(controller);
        var friendViews = (IdleAdventureActorView[])controllerType.GetField("friendlyViews", Flags).GetValue(controller);
        for (int slot = 0; slot < 6; slot++)
        {
            enemies.Add(null);
            var friend = owner.AddComponent<IdleAdventureCombatant>();
            string appearance = slot == 0 ? "Assassin" : slot % 2 == 0 ? "Cangqi" : "Swordsman";
            friend.Initialize(appearance, 1000, 50, 20, 10, true, slot); friend.SetAppearanceKey(appearance); friends.Add(friend);
        }
        var boss = owner.AddComponent<IdleAdventureCombatant>();
        boss.Initialize("BossWhale", 1000, 50, 20, 10, false, 4); boss.SetAppearanceKey("BossWhale"); enemies[4] = boss;
        refresh.Invoke(controller, new object[] { enemies, enemyViews });
        refresh.Invoke(controller, new object[] { friends, friendViews });
        var whale = enemyViews[4].Animation;
        var assassin = friendViews[0].Animation;
        var actors = new BattleActorAnimation[6];
        for (int index = 0; index < actors.Length; index++) actors[index] = friendViews[index].Animation;
        var breath = whale.Resolve(BattleAnimationAction.SkillAttack, "rift_whale_song", 0);
        var binding = breath.effects[0]; var definition = binding.effect;
        var effects = whale.GetComponent<BattleActionEffects>();
        var sample = typeof(BattleActorAnimation).GetMethod("Sample", Flags);
        var updateLabels = typeof(IdleAdventureActorView).GetMethod("LateUpdate", Flags);
        foreach (Vector2 size in new[] { new Vector2(1280,720), new Vector2(1440,1080), new Vector2(1920,1080), new Vector2(2560,1080) })
        {
            root.sizeDelta = size; Canvas.ForceUpdateCanvases();
            camera.aspect = size.x / size.y; camera.orthographicSize = size.y * .5f; ResetRenderTarget(camera, (int)size.x, (int)size.y);
            whale.Rest(); updateLabels.Invoke(enemyViews[4], null);
            foreach (var view in friendViews) { view.Animation.Rest(); updateLabels.Invoke(view, null); }
            Vector3[] formation = new Vector3[6];
            for (int index = 0; index < formation.Length; index++) formation[index] = actors[index].ActorRoot.position;
            foreach (float speed in new[] { 1f, 2f })
            {
                BattlePlaybackClock.SetSpeed(this, speed);
                IEnumerator action = whale.PlayAction(breath, actors[0], new[] { whale }, actors, 0, null, actors, null, null, formation);
                Check(action.MoveNext(), "Whale breath starts with actual full formation at " + size + " " + speed + "x");
                effects.Begin(whale, breath, actors[0], new[] { whale }, actors, 0, actors, formation);
                var instances = (IList)typeof(BattleActionEffects).GetField("instances", Flags).GetValue(effects);
                Check(instances.Count == 1, "Whale creates one beam; definition=" + (definition != null) + " valid=" + (definition != null && definition.IsValid)
                    + " actor=" + whale.IsBound + " targetActive=" + actors[0].isActiveAndEnabled + " targetBound=" + actors[0].IsBound);
                object instance = instances[0];
                var beam = (Image)instance.GetType().GetField("image", Flags).GetValue(instance);
                Vector2 destination = (Vector2)typeof(BattleActionEffects).GetMethod("Destination", Flags).Invoke(effects, new[] { instance });
                foreach (int frame in new[] { 12,18,24,33,42,45,48 })
                {
                    sample.Invoke(whale, new object[] { BattleActorAnimation.SourceTime(breath, frame) + .00001f });
                    float thickness = binding.width * whale.UnitsToPixels;
                    float scale = thickness / definition.referenceHeight;
                    int effectFrame = frame < 33 ? frame : Mathf.FloorToInt(Mathf.Lerp(33, definition.sequence.FrameCount-1, Mathf.InverseLerp(33,49,frame)));
                    Vector3 from = beam.rectTransform.TransformPoint(definition.frameAnchors[effectFrame] * scale);
                    Vector3 tip = beam.rectTransform.TransformPoint(definition.beamTips[effectFrame] * scale);
                    Vector2 mouth = binding.sourceKeys[frame].localPosition * whale.UnitsToPixels;
                    mouth.x *= whale.SourceMirror;
                    Vector3 expected = whale.FootPosition + (Vector3)mouth;
                    Check(Vector3.Distance(from, expected) < .1f, "Beam base follows measured animated mouth: " + size + " frame=" + frame + " speed=" + speed);
                    Vector2 target = Vector2.Lerp(field.InverseTransformPoint(expected), destination, Mathf.Lerp(.12f,1f,Mathf.InverseLerp(12,33,frame)));
                    Check(Vector2.Distance(field.InverseTransformPoint(tip), target) < .1f, "Visible beam tip reaches authored progress and full formation at impact: " + size + " frame=" + frame + " speed=" + speed);
                    Check(thickness < whale.BodyHeight * .32f && thickness > whale.BodyHeight * .25f, "Beam thickness fits mouth opening instead of whole body");
                    if (speed == 1f && (frame == 12 || frame == 33 || frame == 48))
                        ValidateSummonBoss.Capture(camera, "whale-corrected-" + (int)size.x + "x" + (int)size.y + "-" + frame);
                }
                effects.Begin(whale, breath, actors[0], new[] { whale }, actors, 0, new[] { actors[0] }, formation);
                var reduced = (IList)typeof(BattleActionEffects).GetField("instances", Flags).GetValue(effects);
                Vector2 reducedTarget = (Vector2)typeof(BattleActionEffects).GetMethod("Destination", Flags).Invoke(effects, new[] { reduced[0] });
                Check(Vector2.Distance(destination, reducedTarget) < .01f, "Whale beam coverage stays fixed with one survivor");
                (action as IDisposable)?.Dispose(); effects.Clear(); whale.Rest();
            }
            VerifyBackstabLabels(friendViews[0], actors, whale, sample, updateLabels, camera, size);
        }
        BattlePlaybackClock.Release(this);
        DestroyImmediate(field.gameObject); DestroyImmediate(owner);
        root.sizeDelta = new Vector2(1280,800); camera.orthographicSize = 400; camera.aspect = 1.6f; ResetRenderTarget(camera,1280,800);
    }

    private void VerifyBackstabLabels(IdleAdventureActorView view, BattleActorAnimation[] friends, BattleActorAnimation target,
        System.Reflection.MethodInfo sample, System.Reflection.MethodInfo updateLabels, Camera camera, Vector2 size)
    {
        var actor = view.Animation;
        var attack = actor.Resolve(BattleAnimationAction.SkillAttack, "shuoying_backstab", 0);
        var labels = (RectTransform)typeof(IdleAdventureActorView).GetField("labelsAnchor", Flags).GetValue(view);
        var idle = actor.Resolve(BattleAnimationAction.Idle, null, 0);
        idle.TryGetFootContacts(0, out Vector2 idleLeft, out Vector2 idleRight);
        foreach (float speed in new[] { 1f,2f })
        {
            BattlePlaybackClock.SetSpeed(this, speed);
            IEnumerator playback = actor.PlayAction(attack,target,friends,new[]{target},0,null,new[]{target});
            var stack = new Stack<IEnumerator>(); stack.Push(playback);
            int iterations = 0;
            while (actor.CurrentSequence != attack && stack.Count > 0 && iterations++ < 500)
            {
                IEnumerator top = stack.Peek();
                if (!top.MoveNext()) { stack.Pop(); continue; }
                if (top.Current is IEnumerator nested) stack.Push(nested);
                else typeof(BattleActorAnimation).GetMethod("Update",Flags).Invoke(actor,null);
            }
            Check(actor.CurrentSequence == attack, "Backstab begins through real approach movement");
            float initialX = 0f, furthest = 0f;
            for (int frame = 0; frame < attack.FrameCount; frame++)
            {
                sample.Invoke(actor,new object[]{BattleActorAnimation.SourceTime(attack,frame)+.00001f});
                updateLabels.Invoke(view,null);
                attack.TryGetFootContacts(frame,out Vector2 left,out Vector2 right);
                float feetX = view.Body.rectTransform.TransformPoint((left+right)*(.5f*actor.BodyHeight)).x;
                float restX = (idleLeft.x+idleRight.x)*.5f*actor.BodyHeight*actor.SourceMirror;
                float labelX = labels.position.x + restX;
                Check(Mathf.Abs(feetX-labelX)<.1f, "Backstab HP and buffs follow visible body: " + size + " speed=" + speed + " frame=" + frame);
                Check(Mathf.Abs(labels.position.y-actor.ActorRoot.position.y)<.001f,"Backstab labels keep stable vertical baseline");
                if(frame==0) initialX=labels.position.x;
                furthest=Mathf.Max(furthest,Mathf.Abs(labels.position.x-initialX));
                if(speed==1f && (frame==0||frame==28||frame==72))
                    ValidateSummonBoss.Capture(camera,"backstab-hp-"+(int)size.x+"x"+(int)size.y+"-"+frame);
            }
            Check(furthest>actor.BodyHeight*.9f,"Backstab header visibly crosses to the enemy's rear");
            actor.Cancel(); (playback as IDisposable)?.Dispose();
            Check(Vector3.Distance((Vector3)typeof(BattleActorAnimation).GetProperty("LabelPosition",Flags).GetValue(actor),actor.ActorRoot.position)<.001f,"Cancellation clears backstab label offset");
            actor.Bind(view.Body,view.ActorRoot,"backstab-fixture",true,()=>false,"Assassin");
            actor.Rest(); updateLabels.Invoke(view,null);
            Check(Vector3.Distance(labels.position,actor.ActorRoot.position)<.001f,"Backstab cancellation and return remove label offset");
        }
    }
}
