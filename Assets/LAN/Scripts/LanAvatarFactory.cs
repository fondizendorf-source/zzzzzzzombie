using UnityEngine;

/// <summary>
/// Создаёт аватары удалённых игроков из модели главного персонажа.
/// Шаблон снимается с живой модели (уже с бронёй и оружием), затем очищается
/// от скриптов: аватару нужны только Animator и рендереры.
/// </summary>
public static class LanAvatarFactory
{
    private static GameObject template;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        template = null;
    }

    public static GameObject CreateAvatar(string name, Vector3 position, float yaw, CapsuleCollider physicsShape, WeaponSystem weaponSource)
    {
        GameObject root = new GameObject(name);
        root.SetActive(false);
        root.layer = 6;
        root.transform.position = position;
        root.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        GameObject model = CreateModel(root.transform);
        if (model == null)
        {
            GameObject capsule = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            capsule.name = "FallbackAvatar";
            Collider c = capsule.GetComponent<Collider>();
            if (c != null) Object.Destroy(c);
            capsule.transform.SetParent(root.transform, false);
            capsule.transform.localPosition = new Vector3(0f, 1f, 0f);
        }
        else
        {
            Animator animator = model.GetComponentInChildren<Animator>(true);
            if (animator != null)
            {
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.gameObject.AddComponent<LanAnimEventSink>();
            }
        }

        root.AddComponent<PlayerAnimation>();

        WeaponSystem weapons = root.AddComponent<WeaponSystem>();
        weapons.IsRemote = true;
        weapons.ConfigureFrom(weaponSource);

        if (physicsShape != null)
        {
            CapsuleCollider col = root.AddComponent<CapsuleCollider>();
            col.radius = physicsShape.radius;
            col.height = physicsShape.height;
            col.center = physicsShape.center;
            Rigidbody rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
        }

        return root;
    }

    private static GameObject CreateModel(Transform parent)
    {
        if (template == null) CaptureTemplate();
        if (template == null) return null;

        GameObject model = Object.Instantiate(template, parent, false);
        model.SetActive(true);
        return model;
    }

    /// <summary>Части, которые WeaponSystem создаёт в руке хоста: аватар получает своё оружие сам.</summary>
    private static bool IsHeldWeaponPart(string name)
    {
        return name.StartsWith("Weapon_") || name.StartsWith("Offhand_");
    }

    private static void CaptureTemplate()
    {
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player == null) return;

        Animator animator = player.GetComponentInChildren<Animator>(true);
        if (animator == null || animator.transform == player.transform) return;

        Transform model = animator.transform;
        while (model.parent != null && model.parent != player.transform) model = model.parent;

        GameObject copy = Object.Instantiate(model.gameObject);
        copy.name = "LanModelTemplate";
        copy.transform.localPosition = model.localPosition;
        copy.transform.localRotation = model.localRotation;
        copy.transform.localScale = model.localScale;

        Transform[] parts = copy.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i] != null && parts[i] != copy.transform && IsHeldWeaponPart(parts[i].name))
            {
                Object.DestroyImmediate(parts[i].gameObject);
            }
        }

        foreach (MonoBehaviour mb in copy.GetComponentsInChildren<MonoBehaviour>(true)) Object.DestroyImmediate(mb);
        foreach (Collider c in copy.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        foreach (Rigidbody rb in copy.GetComponentsInChildren<Rigidbody>(true)) Object.DestroyImmediate(rb);

        copy.SetActive(false);
        Object.DontDestroyOnLoad(copy);
        template = copy;
    }
}

/// <summary>Пустые обработчики анимационных событий удара для аватаров без логики игрока.</summary>
public class LanAnimEventSink : MonoBehaviour
{
    public void AnimationEvent_StartAttack()
    {
    }

    public void AnimationEvent_EndAttack()
    {
    }
}
