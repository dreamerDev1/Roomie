using System;
using UnityEngine;

// Модуль «Потребности»: три шкалы панды от 0 до 1.
// Со временем сытость и энергия падают, настроение медленно портится, если панду не гладят.
public class PandaNeeds : MonoBehaviour
{
    [Header("Сколько минут шкала падает от 1 до 0")]
    [SerializeField] private float hungerMinutes = 8f;
    [SerializeField] private float moodMinutes = 10f;
    [SerializeField] private float energyMinutes = 12f;

    [Header("Сон")]
    [SerializeField] private float sleepRestoreMinutes = 1.5f;   // за сколько сон восстанавливает энергию

    public float Fullness { get; private set; } = 0.8f;   // сытость
    public float Mood { get; private set; } = 0.8f;       // настроение
    public float Energy { get; private set; } = 0.8f;     // энергия
    public bool Sleeping { get; set; }

    public bool Hungry => Fullness < 0.35f;
    public bool Tired => Energy < 0.25f;
    public bool Rested => Energy > 0.95f;

    public event Action Changed;

    public void Load(float fullness, float mood, float energy, double minutesAway)
    {
        // Пока игрока не было, панда немного проголодалась, но не до нуля
        float away = (float)Math.Min(minutesAway, 60.0);
        Fullness = Mathf.Max(0.2f, fullness - away / (hungerMinutes * 6f));
        Mood = Mathf.Max(0.3f, mood - away / (moodMinutes * 6f));
        Energy = Mathf.Clamp01(energy + away / 30f);
        Changed?.Invoke();
    }

    private void Update()
    {
        float minutes = Time.deltaTime / 60f;
        Fullness = Mathf.Clamp01(Fullness - minutes / hungerMinutes);
        Mood = Mathf.Clamp01(Mood - minutes / moodMinutes * (Hungry ? 2f : 1f));
        Energy = Sleeping
            ? Mathf.Clamp01(Energy + minutes / sleepRestoreMinutes)
            : Mathf.Clamp01(Energy - minutes / energyMinutes);
        Changed?.Invoke();
    }

    public void Eat(float amount)
    {
        Fullness = Mathf.Clamp01(Fullness + amount);
        Mood = Mathf.Clamp01(Mood + amount * 0.3f);
        Changed?.Invoke();
    }

    public void Pet()
    {
        Mood = Mathf.Clamp01(Mood + 0.15f);
        Changed?.Invoke();
    }

    public void Discover()
    {
        Mood = Mathf.Clamp01(Mood + 0.1f);
        Changed?.Invoke();
    }
}
