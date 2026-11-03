using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>Диагностика перед настройкой боя: состояния контроллера, клипы UAL, размер кинжала.</summary>
public static class CombatProbe
{
    [MenuItem("Tools/Zombie Game/Probe Combat Setup")]
    public static void Probe()
    {
        const string controllerPath = "Assets/scr/pla/Player_Combat_Controller.controller";
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
        StringBuilder log = new StringBuilder();

        log.AppendLine("[Probe] Controller: " + (controller != null ? controller.name : "NULL"));

        if (controller != null)
        {
            log.AppendLine("[Probe] Parameters:");
            foreach (AnimatorControllerParameter p in controller.parameters)
            {
                log.AppendLine($"  {p.name} type={p.type}");
            }

            foreach (AnimatorControllerLayer layer in controller.layers)
            {
                log.AppendLine($"[Probe] Layer '{layer.name}' states:");
                DumpStateMachine(layer.stateMachine, "  ", log);
            }
        }

        const string ualPath = "Assets/ThirdParty/UniversalAnimationLibrary/UAL1_Standard.fbx";
        Object[] assets = AssetDatabase.LoadAllAssetsAtPath(ualPath);
        log.AppendLine("[Probe] UAL clips:");
        foreach (Object asset in assets)
        {
            AnimationClip clip = asset as AnimationClip;
            if (clip == null) continue;
            if (clip.name.StartsWith("__preview__", System.StringComparison.Ordinal)) continue;
            if (clip.name.IndexOf("Sword", System.StringComparison.OrdinalIgnoreCase) < 0 &&
                clip.name.IndexOf("Punch", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
            log.AppendLine($"  {clip.name} | {clip.length:0.000}s | human={clip.isHumanMotion}");
        }

        const string daggerPath = "Assets/Kevin Iglesias/Human Animations/Unity Demo Scenes/Human Melee Animations/Prefabs/Weapons/Human_Dagger.prefab";
        GameObject dagger = AssetDatabase.LoadAssetAtPath<GameObject>(daggerPath);
        if (dagger != null)
        {
            GameObject temp = Object.Instantiate(dagger);
            Renderer[] renderers = temp.GetComponentsInChildren<Renderer>();
            Bounds bounds = new Bounds(temp.transform.position, Vector3.zero);
            bool first = true;

            foreach (Renderer renderer in renderers)
            {
                if (first) { bounds = renderer.bounds; first = false; }
                else bounds.Encapsulate(renderer.bounds);
            }

            Vector3 localCenter = temp.transform.InverseTransformPoint(bounds.center);
            log.AppendLine($"[Probe] Dagger renderers={renderers.Length} size={bounds.size} localCenter={localCenter}");
            Object.DestroyImmediate(temp);
        }
        else
        {
            log.AppendLine("[Probe] Dagger prefab NOT FOUND");
        }

        GameObject player = GameObject.FindWithTag("Player");
        if (player != null)
        {
            Animator animator = player.GetComponentInChildren<Animator>();
            log.AppendLine($"[Probe] Player animator={(animator != null ? animator.name : "NULL")} " +
                           $"applyRootMotion={(animator != null && animator.applyRootMotion)} " +
                           $"human={(animator != null && animator.isHuman)}");
        }

        Debug.Log(log.ToString());
    }

    private static void DumpStateMachine(AnimatorStateMachine machine, string indent, StringBuilder log)
    {
        if (machine == null) return;

        log.AppendLine($"{indent}SM '{machine.name}' default={(machine.defaultState != null ? machine.defaultState.name : "NULL")}");

        foreach (ChildAnimatorState child in machine.states)
        {
            AnimatorState state = child.state;
            string motion = state.motion != null ? state.motion.name : "NULL";
            log.AppendLine($"{indent}  State '{state.name}' motion='{motion}' speed={state.speed:0.##}");

            foreach (AnimatorStateTransition transition in state.transitions)
            {
                log.AppendLine($"{indent}    -> {(transition.destinationState != null ? transition.destinationState.name : "EXIT")} " +
                               $"exitTime={transition.exitTime:0.##} hasExit={transition.hasExitTime} dur={transition.duration:0.##} " +
                               $"conds={Conditions(transition)}");
            }
        }

        log.AppendLine($"{indent}  AnyState transitions:");
        foreach (AnimatorStateTransition transition in machine.anyStateTransitions)
        {
            log.AppendLine($"{indent}    -> {(transition.destinationState != null ? transition.destinationState.name : "NULL")} " +
                           $"exitTime={transition.exitTime:0.##} hasExit={transition.hasExitTime} dur={transition.duration:0.##} " +
                           $"conds={Conditions(transition)}");
        }

        foreach (ChildAnimatorStateMachine child in machine.stateMachines)
        {
            DumpStateMachine(child.stateMachine, indent + "  ", log);
        }
    }

    private static string Conditions(AnimatorStateTransition transition)
    {
        StringBuilder text = new StringBuilder();
        foreach (AnimatorCondition condition in transition.conditions)
        {
            if (text.Length > 0) text.Append(" && ");
            text.Append(condition.parameter).Append(' ').Append(condition.mode).Append(' ').Append(condition.threshold);
        }
        return text.Length > 0 ? text.ToString() : "none";
    }
}
