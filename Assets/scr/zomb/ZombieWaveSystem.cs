using UnityEngine;

public class ZombieWaveSystem : MonoBehaviour
{
    // Этот метод вызывается из ZombieAI, когда зомби умирает
    public void ZombieKilled()
    {
        // Пока оставляем пустым, логику волн напишем чуть позже
        Debug.Log("Зомби уничтожен! Сигнал передан в систему волн.");
    }
}
