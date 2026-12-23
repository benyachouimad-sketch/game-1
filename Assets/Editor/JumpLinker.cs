using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

public static class JumpLinker
{
    const string ControllerPath = "Assets/Animations/Animations_player_v2.controller";

    [MenuItem("Tools/Pixel 2D/Link Jump State")]
    public static void LinkJump()
    {
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (controller == null)
        {
            Debug.LogError("[JumpLinker] Controller not found at " + ControllerPath);
            return;
        }

        // 1. Ensure Grounded bool param exists (case-sensitive)
        bool hasGrounded = false;
        foreach (var p in controller.parameters)
            if (p.name == "Grounded") { hasGrounded = true; break; }
        if (!hasGrounded)
            controller.AddParameter("Grounded", AnimatorControllerParameterType.Bool);

        AnimatorState idle = null, move = null, run = null, jump = null;
        foreach (var s in controller.layers[0].stateMachine.states)
        {
            switch (s.state.name)
            {
                case "Idle": idle = s.state; break;
                case "Move": move = s.state; break;
                case "Run": run = s.state; break;
                case "Hero_Jump": jump = s.state; break;
            }
        }

        if (jump == null || idle == null || move == null || run == null)
        {
            Debug.LogError("[JumpLinker] Missing states. Found Idle=" + (idle != null) +
                " Move=" + (move != null) + " Run=" + (run != null) + " Jump=" + (jump != null));
            return;
        }

        // 2. Remove old jump transitions (idempotent - safe to re-run)
        RemoveJumpTransitions(idle);
        RemoveJumpTransitions(move);
        RemoveJumpTransitions(run);
        foreach (var t in jump.transitions) jump.RemoveTransition(t);

        // 3. Grounded == false -> Jump, then move it to position 0 so it is
        //    evaluated BEFORE the existing Speed/attack transitions
        AddGroundedFalse(idle, jump);
        AddGroundedFalse(move, jump);
        AddGroundedFalse(run, jump);

        // 4. Landing exits from Jump, ordered by Speed
        AddJumpExit(jump, idle, "Speed", 0.5f, less: true);   // stopped -> Idle
        AddJumpExit(jump, run, "Speed", 4.75f, less: false);  // fast -> Run
        var toMove = jump.AddTransition(move);                 // fallback -> Move
        toMove.hasExitTime = false;
        toMove.duration = 0.15f;
        toMove.AddCondition(AnimatorConditionMode.If, 0f, "Grounded");

        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        Debug.Log("[JumpLinker] Done. Grounded param + jump transitions linked in " + ControllerPath);
    }

    static void AddGroundedFalse(AnimatorState from, AnimatorState to)
    {
        var t = from.AddTransition(to);
        t.hasExitTime = false;
        t.duration = 0.1f;
        t.AddCondition(AnimatorConditionMode.IfNot, 0f, "Grounded");
        MoveTransitionToFront(from, t);
    }

    // Reorders m_Transitions so this transition is evaluated first
    static void MoveTransitionToFront(AnimatorState state, AnimatorStateTransition t)
    {
        var so = new SerializedObject(state);
        var arr = so.FindProperty("m_Transitions");
        if (arr == null || !arr.isArray) return;
        for (int i = 0; i < arr.arraySize; i++)
        {
            if (arr.GetArrayElementAtIndex(i).objectReferenceValue == t)
            {
                if (i > 0)
                {
                    arr.MoveArrayElement(i, 0);
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
                return;
            }
        }
    }

    static void AddJumpExit(AnimatorState from, AnimatorState to, string param, float threshold, bool less)
    {
        var t = from.AddTransition(to);
        t.hasExitTime = false;
        t.duration = 0.15f;
        t.AddCondition(AnimatorConditionMode.If, 0f, "Grounded");
        t.AddCondition(less ? AnimatorConditionMode.Less : AnimatorConditionMode.Greater, threshold, param);
    }

    static void RemoveJumpTransitions(AnimatorState state)
    {
        foreach (var t in state.transitions)
            if (t.destinationState != null && t.destinationState.name == "Hero_Jump")
                state.RemoveTransition(t);
    }
}
