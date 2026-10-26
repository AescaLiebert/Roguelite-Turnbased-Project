#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using FightingAllstar.Presentation.Combat;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class TauntPriorityPresentationChecks
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static int _assertions;

    [MenuItem("Tools/Fighting Allstar/Checks/Taunt Priority Presentation")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Run the isolated taunt presentation check in Edit mode.");
        _assertions = 0;
        var scene = EditorSceneManager.NewPreviewScene();
        var root = new GameObject("TauntPriorityCheck");
        SceneManager.MoveGameObjectToScene(root, scene);
        var materials = new List<Material>();
        RenderTexture render = null;
        Texture2D capture = null;
        try
        {
            var cameraObject = new GameObject("PreviewCamera", typeof(Camera));
            cameraObject.transform.SetParent(root.transform);
            var camera = cameraObject.GetComponent<Camera>();
            camera.scene = scene;
            camera.transform.position = new Vector3(0, .8f, -10);
            camera.orthographic = true;
            camera.orthographicSize = 3.5f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.055f, .065f, .09f);
            camera.enabled = false;

            var normalRoot = new GameObject("NormalReticle");
            normalRoot.transform.SetParent(root.transform);
            var normal = normalRoot.AddComponent<TargetReticle>();
            normal.SetTauntAppearance(false);
            var controller = root.AddComponent<CoreBattleSceneController>();
            controller.enabled = false;
            Set(controller, "_targetReticle", normal);
            Call(controller, "EnsureTargetReticle");
            var state = new BattleState { Phase = BattlePhase.Planning, ActingSide = TeamSide.Player };
            var views = (Dictionary<string, GameObject>)Get(controller, "_fighterViews");
            foreach (var side in new[] { TeamSide.Player, TeamSide.Opponent })
            for (var slot = 0; slot < 3; slot++)
            {
                var fighter = new FighterState { Id = side + "-" + slot, Side = side, FormationSlot = slot,
                    Health = 100, Definition = new CharacterDefinition { Id = side + "-" + slot, BaseStats = new StatBlock { MaxHealth = 100 } } };
                state.Team(side).Fighters.Add(fighter);
                var actor = new GameObject(fighter.Id);
                actor.transform.SetParent(root.transform);
                actor.transform.position = new Vector3((slot - 1) * 2.5f, side == TeamSide.Opponent ? 1.2f : -1.9f, 0);
                var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                body.transform.SetParent(actor.transform, false);
                body.transform.localPosition = new Vector3(0, .65f, 0);
                body.transform.localScale = new Vector3(.65f, .7f, .65f);
                var material = new Material(Shader.Find("Unlit/Color"));
                material.color = side == TeamSide.Player ? new Color(.18f, .4f, .6f) : new Color(.55f, .3f, .2f);
                materials.Add(material);
                body.GetComponent<Renderer>().sharedMaterial = material;
                views.Add(fighter.Id, actor);
                StatusSystem.Apply(fighter, fighter.Id, side,
                    new StatusRecipeDefinition { Id = "visual-taunt", Behavior = StatusBehavior.Taunt, DefaultDuration = 5 },
                    "taunt-" + slot, "visual", slot + 1);
            }
            Set(controller, "_snapshot", state);
            Set(controller, "_displayState", state);
            Set(controller, "_openingSequenceComplete", true);
            controller.GetType().GetProperty("PresentationPhase").SetValue(controller, BattlePresentationPhase.Planning);
            Call(controller, "UpdateTauntVisuals");
            Call(controller, "UpdateTargetVisual");
            var opponentReticle = (TargetReticle)Get(controller, "_opponentTauntReticle");
            Require(opponentReticle.CurrentTarget == views["Opponent-2"].transform,
                "The enemy's newest taunt must own the red circle.");
            Require(root.GetComponentsInChildren<TargetReticle>(true).Length == 2,
                "Only normal enemy selection and enemy taunt reticles should exist, even when allies are taunting.");
            Require(normal.gameObject.activeSelf && normal.CurrentTarget == views["Opponent-0"].transform,
                "The player's chosen fallback must stay visible while an enemy taunt is active.");
            Call(controller, "SelectTarget", "Opponent-1");
            Require(normal.CurrentTarget == views["Opponent-1"].transform && opponentReticle.CurrentTarget == views["Opponent-2"].transform,
                "Clicking another target must change the chosen fallback without changing the active taunt circle.");
            Require(opponentReticle.GetComponentInChildren<Image>(true).sprite.name == "ActiveTauntReticle", "Taunt must use the red artwork.");
            Require(!opponentReticle.GetComponentInChildren<Image>(true).raycastTarget, "Taunt circle must not intercept clicks.");
            var normalSize = normal.GetComponentInChildren<Image>(true).rectTransform.sizeDelta.x;
            var tauntSize = opponentReticle.GetComponentInChildren<Image>(true).rectTransform.sizeDelta.x;
            Require(Mathf.Approximately(tauntSize, normalSize * 1.75f), "Active taunt circle must be 75% larger than the normal circle.");
            Require(Vector3.Distance(opponentReticle.TargetWorldPosition, views["Opponent-2"].GetComponentInChildren<Renderer>().bounds.center) < .001f,
                "The taunt reticle must anchor at the model's middle center.");

            foreach (BattlePresentationPhase phase in Enum.GetValues(typeof(BattlePresentationPhase)))
            {
                if (phase == BattlePresentationPhase.Planning) continue;
                controller.GetType().GetProperty("PresentationPhase").SetValue(controller, phase);
                Call(controller, "UpdateTargetVisual");
                Call(controller, "UpdateTauntVisuals");
                Require(!normal.gameObject.activeSelf && !opponentReticle.gameObject.activeSelf,
                    "Every reticle must stay hidden during " + phase + ".");
            }
            controller.GetType().GetProperty("PresentationPhase").SetValue(controller, BattlePresentationPhase.Planning);
            state.ActingSide = TeamSide.Opponent;
            Call(controller, "UpdateTargetVisual");
            Call(controller, "UpdateTauntVisuals");
            Require(!normal.gameObject.activeSelf && !opponentReticle.gameObject.activeSelf,
                "Reticles must stay hidden while the opponent is acting.");
            state.ActingSide = TeamSide.Player;
            foreach (var flag in new[] { "_isPlayingEvents", "_isAnimatingCards", "_commitPending" })
            {
                Set(controller, flag, true);
                Call(controller, "UpdateTargetVisual");
                Call(controller, "UpdateTauntVisuals");
                Require(!normal.gameObject.activeSelf && !opponentReticle.gameObject.activeSelf,
                    "Every reticle must stay hidden while " + flag + " is active.");
                Set(controller, flag, false);
            }
            Call(controller, "UpdateTargetVisual");
            Call(controller, "UpdateTauntVisuals");
            Require(normal.gameObject.activeSelf && opponentReticle.gameObject.activeSelf,
                "Taunt reticles must return when the player resumes planning.");

            render = new RenderTexture(1280, 720, 24);
            camera.targetTexture = render;
            foreach (var reticle in new[] { normal, opponentReticle })
            {
                var canvas = reticle.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = 1;
                if (reticle.CurrentTarget == null) continue;
                var image = reticle.GetComponentInChildren<Image>(true);
                var point = camera.WorldToViewportPoint(reticle.TargetWorldPosition);
                var rect = image.rectTransform;
                rect.anchorMin = rect.anchorMax = new Vector2(point.x, point.y);
                rect.anchoredPosition = Vector2.zero;
                rect.localScale = Vector3.one;
            }
            Canvas.ForceUpdateCanvases();
            camera.Render();
            var previous = RenderTexture.active;
            try
            {
                RenderTexture.active = render;
                capture = new Texture2D(1280, 720, TextureFormat.RGBA32, false);
                capture.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                capture.Apply();
            }
            finally { RenderTexture.active = previous; }
            Directory.CreateDirectory("Artifacts/TauntPriority");
            File.WriteAllBytes("Artifacts/TauntPriority/ActiveTauntPresentation.png", capture.EncodeToPNG());

            state.Opponent.Fighters[2].Statuses.Instances.Clear();
            Call(controller, "UpdateTauntVisuals");
            Require(opponentReticle.CurrentTarget == views["Opponent-1"].transform, "Removal must move the circle to the previous taunt.");
            state.Opponent.Fighters[1].Health = 0;
            Call(controller, "UpdateTauntVisuals");
            Require(opponentReticle.CurrentTarget == views["Opponent-0"].transform, "Defeat must move the circle to the next living taunt.");
            state.Opponent.Fighters[0].Statuses.Instances.Clear();
            Call(controller, "UpdateTauntVisuals");
            Require(!opponentReticle.gameObject.activeSelf && opponentReticle.CurrentTarget == null, "No taunt must hide its circle.");
            Call(controller, "UpdateTargetVisual");
            Require(normal.gameObject.activeSelf && Vector3.Distance(normal.TargetWorldPosition,
                    normal.CurrentTarget.GetComponentInChildren<Renderer>().bounds.center) < .001f,
                "Normal selection must use the model's middle center during player planning.");
            state.Phase = BattlePhase.Complete;
            Call(controller, "UpdateTargetVisual");
            Call(controller, "UpdateTauntVisuals");
            Require(!normal.gameObject.activeSelf && !opponentReticle.gameObject.activeSelf, "Completion must hide all circles.");
            Debug.Log("PASS: " + _assertions + " taunt presentation assertions. Artifacts/TauntPriority/ActiveTauntPresentation.png");
        }
        finally
        {
            if (render != null) { render.Release(); UnityEngine.Object.DestroyImmediate(render); }
            if (capture != null) UnityEngine.Object.DestroyImmediate(capture);
            foreach (var material in materials) UnityEngine.Object.DestroyImmediate(material);
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    private static object Get(object target, string field) => target.GetType().GetField(field, Private).GetValue(target);
    private static void Set(object target, string field, object value) => target.GetType().GetField(field, Private).SetValue(target, value);
    private static void Call(object target, string method, params object[] arguments) => target.GetType().GetMethod(method, Private).Invoke(target, arguments);
    private static void Require(bool condition, string message) { _assertions++; if (!condition) throw new Exception(message); }
}
#endif
