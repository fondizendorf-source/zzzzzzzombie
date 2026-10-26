using UnityEngine;

public class AnimationEventReceiver : MonoBehaviour
{
    private PlayerController playerController;

    void Start()
    {
        // Автоматически находим скрипт движения на родителе 'player'
        playerController = GetComponentInParent<PlayerController>();
    }

    public void AnimationEvent_StartAttack()
    {
        if (playerController != null) playerController.AnimationEvent_StartAttack();
    }

    public void AnimationEvent_EndAttack()
    {
        if (playerController != null) playerController.AnimationEvent_EndAttack();
    }
}
