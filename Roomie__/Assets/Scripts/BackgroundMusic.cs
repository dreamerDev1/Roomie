using UnityEngine;

// Фоновая мелодия игры: играет по кругу, тихо нарастает при старте.
[RequireComponent(typeof(AudioSource))]
public class BackgroundMusic : MonoBehaviour
{
    [SerializeField] [Range(0f, 1f)] private float volume = 0.35f;
    [SerializeField] private float fadeInSeconds = 3f;

    private AudioSource _source;

    private void Start()
    {
        _source = GetComponent<AudioSource>();
        _source.loop = true;
        _source.spatialBlend = 0f;   // звучит одинаково, куда бы игрок ни повернулся
        _source.volume = 0f;
        if (_source.clip != null) _source.Play();
    }

    private void Update()
    {
        if (_source.volume < volume)
            _source.volume = Mathf.MoveTowards(_source.volume, volume, Time.deltaTime * volume / Mathf.Max(0.01f, fadeInSeconds));
    }
}
