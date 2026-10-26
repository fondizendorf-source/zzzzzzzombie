using UnityEngine;

/// <summary>
/// Маркер старой системы строительства. Оставлен для совместимости:
/// теперь постройки ставятся в любом месте карты через BuildManager (призрак + ЛКМ),
/// поэтому клик по грядке больше ничего не покупает.
/// </summary>
public class BuildZoneLogic : MonoBehaviour
{
    [SerializeField] private int maxBuildingsCount = 3;

    private void Start()
    {
        if (GetComponent<Collider>() == null)
        {
            Debug.LogWarning($"[{gameObject.name}] У грядки нет коллайдера, но это больше не мешает строительству.");
        }
    }

    // Старый обработчик клика намеренно отключён.
    private void OnMouseDown()
    {
    }
}
