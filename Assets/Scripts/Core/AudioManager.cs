using System.Collections;
using UnityEngine;

public class AudioManager : MonoBehaviour
{
    public static AudioManager Instance { get; private set; }

    [Header("Audio Sources")]
    [SerializeField] public AudioSource sfxSource;
    [SerializeField] public AudioSource musicSource;

    [Header("Audio Clips")]
    [SerializeField] private AudioClip[] sfxClips;
    [SerializeField] public AudioClip[] musicClips;

    private void Awake()
    {
        // Singleton pattern
        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }
        else
        {
            Destroy(gameObject);
        }
    }

    // Play a sound effect.
    public void PlaySFX(string name, float volume = 1f, float pitch = 1f)
    {
        AudioClip clip = GetSFXClipByName(name);
        if (clip != null)
        {
            sfxSource.PlayOneShot(clip, volume);
            sfxSource.pitch = pitch;
        }
    }

    // Play a sound effect with random pitch variation within a specified range.
    public void PlaySFXPitch(string name, float volume = 1f, float minPitch = 0.9f, float maxPitch = 1.1f)
    {
        AudioClip clip = GetSFXClipByName(name);
        if (clip != null)
        {
            sfxSource.pitch = Random.Range(minPitch, maxPitch); // Randomize pitch
            sfxSource.PlayOneShot(clip, volume);
        }
    }

    // Play a sound effect from a specific AudioSource.
    public void PlaySFXFromSource(string name, AudioSource source, float volume = 1f, float pitch = 1f, bool loop = false)
    {
        AudioClip clip = GetSFXClipByName(name);
        if (clip != null)
        {
            source.clip = clip;
            source.volume = volume;
            source.pitch = pitch;
            source.loop = loop;
            source.Play();
        }
    }

    // Play a sound effect from a specific AudioSource with random pitch variation within a specified range.
    public void PlaySFXFromSourcePitch(string name, AudioSource source, float volume = 1f, float minPitch = 0.9f, float maxPitch = 1.1f, bool loop = false)
    {
        AudioClip clip = GetSFXClipByName(name);
        if (clip != null)
        {
            source.clip = clip;
            source.volume = volume;
            source.pitch = Random.Range(minPitch, maxPitch); // Randomize pitch
            source.loop = loop;
            source.Play();
        }
    }


    // Play music.
    public void PlayMusic(string name, float volume = 0.3f, bool loop = true)
    {
        AudioClip clip = GetMusicClipByName(name);
        if (clip != null)
        {
            musicSource.clip = clip;
            musicSource.volume = volume;
            musicSource.loop = loop;
            musicSource.Play();
        }
    }

    // Play a sound effect with looping enabled.
    public void PlaySFXWithLoop(string name, float volume = 1f, float pitch = 1f)
    {
        AudioClip clip = GetSFXClipByName(name);
        if (clip != null)
        {
            sfxSource.clip = clip;
            sfxSource.volume = volume;
            sfxSource.pitch = pitch;
            sfxSource.loop = true;
            sfxSource.Play();
        }
    }

    // Play a one-shot sound effect from a specific AudioSource.
    public void PlaySFXOneShotFromSource(string name, AudioSource source, float volume = 1f, float pitch = 1f)
    {
        AudioClip clip = GetSFXClipByName(name);
        if (clip != null)
        {
            source.pitch = pitch;
            source.PlayOneShot(clip, volume);
        }
    }

    // New method to play SFX with a delay
    public void PlaySFXWithDelay(string name, float delay, AudioSource source = null, float volume = 1f, float pitch = 1f, bool loop = false)
    {
        StartCoroutine(PlaySFXAfterDelay(name, delay, source, volume, pitch, loop));
    }

    private IEnumerator PlaySFXAfterDelay(string name, float delay, AudioSource source, float volume, float pitch, bool loop)
    {
        yield return new WaitForSeconds(delay);

        AudioClip clip = GetSFXClipByName(name);
        if (clip != null)
        {
            if (source == null)
            {
                source = sfxSource;
            }
            source.clip = clip;
            source.volume = volume;
            source.pitch = pitch;
            source.loop = loop;
            source.Play();
        }
    }

    public void StopSFXLoop(AudioSource source, bool stop = true)
{
    if (source.isPlaying)
    {
            source.loop = false;
            if(stop)
                source.Stop();
    }
}
    public float GetClipLength(string clipName)
    {
        AudioClip clip = GetSFXClipByName(clipName);
        if (clip != null)
        {
            return clip.length;
        }
        return 0f;
    }


    private AudioClip GetSFXClipByName(string name)
    {
        return System.Array.Find(sfxClips, clip => clip.name == name);
    }

    private AudioClip GetMusicClipByName(string name)
    {
        return System.Array.Find(musicClips, clip => clip.name == name);
    }

    // Additional methods to stop music, change volume, etc.
    public void StopMusic()
    {
        musicSource.Stop();
    }

    public void StopSFX()
    {
        sfxSource.Stop();
    }

    public void StopAllAudio()
    {
        musicSource.Stop();
        sfxSource.Stop();
    }

    public void SetMusicVolume(float volume)
    {
        musicSource.volume = volume;
    }

    public void SetSFXVolume(float volume)
    {
        sfxSource.volume = volume;
    }

    public bool IsSFXPlaying(string name)
    {
        AudioClip clip = GetSFXClipByName(name);
        return clip != null && sfxSource.isPlaying && sfxSource.clip == clip;
    }

    // Call this function with the scene name to change the music
    public void PlayMusicForScene(string sceneName)
    {
        switch (sceneName)
        {
            case "MenuTest":
                PlayMusic("Main_song");
                break;
            case "Main":
                PlayMusic("9AM");
                break;
            case "TestHouse":
                PlayMusic("12AM");
                break;
            case "TestHouse 1":
                PlayMusic("4PM");
                break;
            case "TestHouse 2":
                PlayMusic("11PM");
                break;
            case "TestHouse 3":
                PlayMusic("7PM");
                break;
            case "Boss":
                PlayMusic("Ending_song");
                break;
            default:
                PlayMusic("12AM");
                break;
        }
    }
}
