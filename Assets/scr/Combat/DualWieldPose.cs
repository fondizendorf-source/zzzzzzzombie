using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Поза двойного оружия: зеркалит ведущую руку на вторую после работы Animator.
/// Благодаря этому оба клинка реально участвуют в ударе, а не просто висят.
/// Кости пальцев тоже зеркалятся, чтобы вторая кисть сжимала рукоять.
///
/// Клипы DualWield_1 и DualWield_3 собраны из левого удара, DualWield_2 — из
/// правого. Поэтому направление зеркала выбирается по текущему клипу: для
/// левого удара правая рука повторяет левую, для правого — наоборот.
/// </summary>
[DefaultExecutionOrder(-50)]
public class DualWieldPose : MonoBehaviour
{
    private struct BonePair
    {
        public Transform right;
        public Transform left;
        public Quaternion rightToLeft;
        public Quaternion leftToRight;
    }

    private Animator animator;
    private Transform characterRoot;
    private PlayerHealth health;
    private readonly List<BonePair> pairs = new List<BonePair>();
    private readonly List<Quaternion> currentLeft = new List<Quaternion>();
    private readonly List<Quaternion> currentRight = new List<Quaternion>();

    private bool initialized;
    private bool active;
    private float weight;

    // 0 — ведёт правая рука, 1 — ведёт левая. Плавно переключается между
    // шагами комбо, чтобы на переходах не было рывка.
    private float directionBlend;

    public bool IsInitialized => initialized;
    public bool IsActive => active;

    public void Init(Animator sourceAnimator, Transform root)
    {
        animator = sourceAnimator;
        characterRoot = root;
        health = root != null ? root.GetComponent<PlayerHealth>() : null;
        pairs.Clear();
        currentLeft.Clear();
        currentRight.Clear();
        initialized = false;
        weight = 0f;
        directionBlend = 0f;

        if (animator == null || characterRoot == null) return;

        Transform rightShoulder = animator.GetBoneTransform(HumanBodyBones.RightShoulder);
        Transform rightUpperArm = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
        Transform rightLowerArm = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
        Transform rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
        Transform leftShoulder = animator.GetBoneTransform(HumanBodyBones.LeftShoulder);
        Transform leftUpperArm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        Transform leftLowerArm = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        Transform leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);

        if (rightUpperArm == null || rightLowerArm == null || rightHand == null ||
            leftUpperArm == null || leftLowerArm == null || leftHand == null)
        {
            return;
        }

        AddPair(rightShoulder, leftShoulder);
        AddPair(rightUpperArm, leftUpperArm);
        AddPair(rightLowerArm, leftLowerArm);
        AddPair(rightHand, leftHand);
        AddFingerPairs(rightHand, leftHand);

        initialized = pairs.Count > 0;
    }

    public void SetActive(bool value)
    {
        active = value;
        enabled = true;
    }

    private void AddFingerPairs(Transform rightHand, Transform leftHand)
    {
        Transform[] rightBones = rightHand.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < rightBones.Length; i++)
        {
            Transform right = rightBones[i];
            if (right == null || right == rightHand) continue;

            string name = right.name;
            if (!name.EndsWith(".R", System.StringComparison.Ordinal)) continue;

            string leftName = name.Substring(0, name.Length - 2) + ".L";
            Transform left = FindChildByName(leftHand, leftName);
            if (left != null) AddPair(right, left);
        }
    }

    private static Transform FindChildByName(Transform root, string name)
    {
        if (root == null) return null;
        if (root.name == name) return root;

        for (int i = 0; i < root.childCount; i++)
        {
            Transform found = FindChildByName(root.GetChild(i), name);
            if (found != null) return found;
        }

        return null;
    }

    private void AddPair(Transform right, Transform left)
    {
        if (right == null || left == null) return;

        for (int i = 0; i < pairs.Count; i++)
        {
            if (pairs[i].right == right) return;
        }

        pairs.Add(new BonePair
        {
            right = right,
            left = left,
            rightToLeft = ComputeCorrection(right, left),
            leftToRight = ComputeCorrection(left, right)
        });
        currentLeft.Add(Quaternion.identity);
        currentRight.Add(Quaternion.identity);
    }

    /// <summary>
    /// Поправка на разную ориентацию костей в bind-позе. Без неё зеркало
    /// выворачивает кисть и предплечье.
    /// </summary>
    private Quaternion ComputeCorrection(Transform source, Transform target)
    {
        if (!TryGetBindRotation(source, out Quaternion sourceBind) ||
            !TryGetBindRotation(target, out Quaternion targetBind))
        {
            return Quaternion.identity;
        }

        Quaternion rootInv = Quaternion.Inverse(characterRoot.rotation);
        Quaternion sourceLocal = rootInv * sourceBind;
        Quaternion targetLocal = rootInv * targetBind;
        Quaternion mirrored = Mirror(sourceLocal);
        return Quaternion.Inverse(mirrored) * targetLocal;
    }

    private bool TryGetBindRotation(Transform bone, out Quaternion rotation)
    {
        rotation = Quaternion.identity;
        if (bone == null) return false;

        SkinnedMeshRenderer[] renderers =
            characterRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true);

        for (int r = 0; r < renderers.Length; r++)
        {
            SkinnedMeshRenderer renderer = renderers[r];
            if (renderer == null || renderer.sharedMesh == null) continue;

            Transform[] bones = renderer.bones;
            Matrix4x4[] bindposes = renderer.sharedMesh.bindposes;
            if (bones == null || bindposes == null) continue;

            int count = Mathf.Min(bones.Length, bindposes.Length);
            for (int i = 0; i < count; i++)
            {
                if (bones[i] != bone) continue;

                // bindposes хранят переход из пространства меша в пространство
                // кости, поэтому матрица кости в bind-позе — это обратная матрица.
                Matrix4x4 bind = renderer.transform.localToWorldMatrix *
                                 bindposes[i].inverse;
                rotation = bind.rotation;
                return true;
            }
        }

        return false;
    }

    /// <summary>Отражение поворота через плоскость X=0 в локальном пространстве персонажа.</summary>
    private static Quaternion Mirror(Quaternion q)
    {
        return new Quaternion(q.x, -q.y, -q.z, q.w);
    }

    /// <summary>
    /// Какой рукой ведёт текущий клип. DualWield_1/3 — левые удары,
    /// DualWield_2 — правый. Для остальных клипов ведёт правая рука.
    /// </summary>
    private bool IsLeftDominantClip()
    {
        if (animator == null) return false;

        AnimatorClipInfo[] clips = animator.GetCurrentAnimatorClipInfo(0);
        if (clips == null || clips.Length == 0) return false;

        string bestName = null;
        float bestWeight = -1f;

        for (int i = 0; i < clips.Length; i++)
        {
            AnimationClip clip = clips[i].clip;
            if (clip == null || clips[i].weight <= bestWeight) continue;

            bestWeight = clips[i].weight;
            bestName = clip.name;
        }

        if (string.IsNullOrEmpty(bestName)) return false;

        return bestName.EndsWith("DualWield_1", System.StringComparison.Ordinal) ||
               bestName.EndsWith("DualWield_3", System.StringComparison.Ordinal);
    }

    private void LateUpdate()
    {
        if (!initialized || characterRoot == null) return;

        float targetWeight = active && (health == null || !health.IsDead) ? 1f : 0f;
        weight = Mathf.MoveTowards(weight, targetWeight, 12f * Time.deltaTime);
        if (weight <= 0.0001f) return;

        bool leftDominant = IsLeftDominantClip();
        directionBlend = Mathf.MoveTowards(directionBlend, leftDominant ? 1f : 0f,
            10f * Time.deltaTime);

        for (int i = 0; i < pairs.Count; i++)
        {
            currentLeft[i] = pairs[i].left.rotation;
            currentRight[i] = pairs[i].right.rotation;
        }

        Quaternion rootRotation = characterRoot.rotation;
        Quaternion rootInv = Quaternion.Inverse(rootRotation);

        // На переходах между левым и правым ударом обе руки частично
        // подтягиваются к зеркалу, поэтому смена ведущей руки проходит плавно.
        float leftMirrorWeight = weight * (1f - directionBlend);
        float rightMirrorWeight = weight * directionBlend;

        for (int i = 0; i < pairs.Count; i++)
        {
            BonePair pair = pairs[i];
            if (pair.right == null || pair.left == null) continue;

            if (leftMirrorWeight > 0.0001f)
            {
                Quaternion rightLocal = rootInv * currentRight[i];
                Quaternion targetLocal = Mirror(rightLocal) * pair.rightToLeft;
                Quaternion targetWorld = rootRotation * targetLocal;
                pair.left.rotation = Quaternion.Slerp(currentLeft[i], targetWorld,
                    leftMirrorWeight);
            }

            if (rightMirrorWeight > 0.0001f)
            {
                Quaternion leftLocal = rootInv * currentLeft[i];
                Quaternion targetLocal = Mirror(leftLocal) * pair.leftToRight;
                Quaternion targetWorld = rootRotation * targetLocal;
                pair.right.rotation = Quaternion.Slerp(currentRight[i], targetWorld,
                    rightMirrorWeight);
            }
        }
    }
}
