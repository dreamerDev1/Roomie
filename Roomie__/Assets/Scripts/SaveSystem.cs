using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Модуль «Сохранение и статистика»: состояние панды и статистика хранятся в JSON-файле на шлеме.
// При следующем запуске панда помнит, какие места уже нашла, и немного проголодалась, пока тебя не было.
public class SaveSystem : MonoBehaviour
{
    [Serializable]
    public class Data
    {
        public float fullness = 0.8f, mood = 0.8f, energy = 0.8f;
        public long lastSeenTicks;
        public int feeds, pets, sessions;
        public float minutesTogether;
        public List<string> discovered = new List<string>();
    }

    [SerializeField] private PandaNeeds needs;
    [SerializeField] private float autosaveSeconds = 10f;

    public Data Stats { get; private set; } = new Data();
    private string Path => System.IO.Path.Combine(Application.persistentDataPath, "roomie_save.json");
    private float _timer;

    private void Start()
    {
        if (File.Exists(Path))
        {
            try { Stats = JsonUtility.FromJson<Data>(File.ReadAllText(Path)) ?? new Data(); }
            catch (Exception e) { Debug.LogWarning("[Roomie] Сохранение повреждено, начинаем заново: " + e.Message); Stats = new Data(); }
            double away = Stats.lastSeenTicks > 0 ? (DateTime.UtcNow - new DateTime(Stats.lastSeenTicks)).TotalMinutes : 0;
            needs.Load(Stats.fullness, Stats.mood, Stats.energy, away);
        }
        Stats.sessions++;
        Save();
    }

    private void Update()
    {
        Stats.minutesTogether += Time.deltaTime / 60f;
        _timer += Time.deltaTime;
        if (_timer >= autosaveSeconds) { _timer = 0f; Save(); }
    }

    public bool IsDiscovered(string label) => Stats.discovered.Contains(label);

    public void Discover(string label)
    {
        if (!Stats.discovered.Contains(label)) Stats.discovered.Add(label);
        Save();
    }

    public void Save()
    {
        Stats.fullness = needs.Fullness;
        Stats.mood = needs.Mood;
        Stats.energy = needs.Energy;
        Stats.lastSeenTicks = DateTime.UtcNow.Ticks;
        try { File.WriteAllText(Path, JsonUtility.ToJson(Stats, true)); }
        catch (Exception e) { Debug.LogWarning("[Roomie] Не удалось сохранить: " + e.Message); }
    }

    // Шлем снят или приложение свёрнуто — сохраняем сразу
    private void OnApplicationPause(bool paused) { if (paused) Save(); }
    private void OnApplicationQuit() => Save();
}
