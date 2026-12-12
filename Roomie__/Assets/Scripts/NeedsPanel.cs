using UnityEngine;
using UnityEngine.UI;

// Модуль «Интерфейс»: маленькая панель над левым контроллером, как часы на руке.
// Три шкалы (сытость, настроение, энергия), что сейчас делает панда, сколько мест она нашла, и кнопка выхода из игры.
public class NeedsPanel : MonoBehaviour
{
    [SerializeField] private PandaNeeds needs;
    [SerializeField] private PandaBrain panda;
    [SerializeField] private RoomScanner room;
    [SerializeField] private SaveSystem save;
    [SerializeField] private Image fullnessBar, moodBar, energyBar;
    [SerializeField] private Text status, places;

    private void Update()
    {
        fullnessBar.fillAmount = needs.Fullness;
        moodBar.fillAmount = needs.Mood;
        energyBar.fillAmount = needs.Energy;
        fullnessBar.color = Color.Lerp(new Color(0.9f, 0.3f, 0.25f), new Color(0.95f, 0.6f, 0.2f), needs.Fullness);
        status.text = panda.Status;
        int total = room.Places.Count;
        places.text = room.Ready
            ? (room.HasRoom ? $"Найдено мест: {save.Stats.discovered.Count} из {total}, залезть можно: {room.Places.FindAll(p => p.CanJump).Count}"
                            : $"Без скана. Отмечено мебели: {room.Marks.Count} (левый курок)")
            : "Ищем комнату…";
    }

    // Кнопка «Выход»: сохраняем прогресс и закрываем игру
    public void QuitGame()
    {
        save.Save();
        Application.Quit();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#endif
    }
}
