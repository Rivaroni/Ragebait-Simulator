using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// One place every sound in the game goes out through.
//
// Two things drove the shape of this script, and both are timing concerns
// rather than audio concerns:
//
// 1. LOOKUP MUST NOT ALLOCATE. Sounds fire on the same frames the game is
//    grading taps to the millisecond. The old lookup was
//    `Array.Find(sfxClips, clip => clip.name == name)`, which allocated a
//    closure and a delegate per call and marshalled a fresh managed string out
//    of native code for every clip it walked. A dictionary built once in Awake
//    turns that into a hash and nothing else.
//
// 2. ONE-SHOTS NEED THEIR OWN VOICES. `pitch` belongs to an AudioSource, not to
//    an individual PlayOneShot, so randomising pitch on a shared source bends
//    every sound still ringing on it — a bark could retune the chomp that came
//    before it. A small round-robin of voices gives each one-shot its own pitch
//    and, as a bonus, a hard cap on how many can overlap.
public class AudioManager : MonoBehaviour
{
    public static AudioManager Instance { get; private set; }

    [Header("Audio Sources")]
    [Tooltip("Template for one-shot playback: the voice pool is cloned from " +
             "this, so its mixer group and spatial settings carry over, and its " +
             "volume becomes the master SFX level. Looping SFX play on it " +
             "directly; fire-and-forget SFX go to the clones instead.")]
    [SerializeField] public AudioSource sfxSource;
    [SerializeField] public AudioSource musicSource;

    [Header("Audio Clips")]
    [SerializeField] private AudioClip[] sfxClips;
    [SerializeField] public AudioClip[] musicClips;

    [Header("Voices")]
    [Tooltip("How many one-shot sounds can overlap. Each is a real AudioSource, " +
             "so this is also the ceiling on simultaneous SFX — which is the " +
             "point. Past about 8 overlapping voices a phone speaker is mush " +
             "anyway, and the oldest gets recycled.")]
    [Min(1)] public int sfxVoices = 8;

    // Name → clip, built once. Case-sensitive, matching the old Array.Find.
    Dictionary<string, AudioClip> sfxByName;
    Dictionary<string, AudioClip> musicByName;

    // Round-robin one-shot voices, cloned from sfxSource.
    //
    // sfxSource itself is deliberately NOT one of them. It's the template (and
    // the source looping sounds play on), and PlayOn writes straight to
    // `.volume` — if it doubled as a voice, that write would silently rescale
    // every later one-shot that landed on it, so the same sound would be a
    // different loudness depending on which slot the round-robin handed out.
    AudioSource[] voices;
    int nextVoice;

    // What each voice most recently played. PlayOneShot doesn't set source.clip,
    // so this is the only way to answer IsSFXPlaying for pooled one-shots.
    AudioClip[] voiceClips;

    // Master volumes, applied on top of each call's own volume. Held here rather
    // than on the sources because there are now several of them.
    float sfxVolume = 1f;
    float musicVolume = 1f;

    // The per-track level the CALLER asked for, remembered separately from the
    // master so a live volume change can be recomputed as track * master.
    //
    // The obvious alternative — rescaling source.volume by newMaster/oldMaster —
    // has a trap: once the master hits 0 the old value is gone and every later
    // change multiplies 0 by something, so the slider mutes the game and can
    // never bring it back. Keeping the two numbers apart means 0 is just a
    // number like any other.
    float musicTrackVolume = 1f;
    float loopTrackVolume = 1f;

    // Names already complained about, so a typo logs once instead of once per
    // attack for the rest of the run.
    HashSet<string> warnedNames;

    void Awake()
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
            return;   // don't build voices/tables for an instance about to die
        }

        sfxByName = BuildTable(sfxClips, "SFX");
        musicByName = BuildTable(musicClips, "music");

        // Whatever the template source was authored at becomes the master SFX
        // level, and the source is then normalised to 1 so that level is applied
        // exactly once — in the volume argument — rather than a second time by
        // the source itself.
        if (sfxSource != null)
        {
            sfxVolume = sfxSource.volume;
            sfxSource.volume = 1f;
        }
        else
        {
            // Every path is null-guarded, so an unassigned source doesn't crash
            // — it just makes PlaySFX a silent no-op, which looks exactly like
            // a missing clip or a muted mixer. Say so once instead.
            Debug.LogWarning("[AudioManager] No sfxSource assigned, so there's no voice " +
                             "pool: PlaySFX will do nothing. Drop an AudioSource on this " +
                             "GameObject and assign it.", this);
        }

        if (musicSource != null) musicVolume = musicSource.volume;

        BuildVoices();
    }

    // ---- Setup ---------------------------------------------------------------

    Dictionary<string, AudioClip> BuildTable(AudioClip[] clips, string label)
    {
        var table = new Dictionary<string, AudioClip>(clips != null ? clips.Length : 0);
        if (clips == null) return table;

        foreach (var clip in clips)
        {
            // A null slot in the array used to throw inside Array.Find's
            // predicate. Skipping it loudly is more useful than crashing.
            if (clip == null)
            {
                Debug.LogWarning($"[AudioManager] Empty slot in the {label} clip list.", this);
                continue;
            }

            if (table.ContainsKey(clip.name))
            {
                Debug.LogWarning($"[AudioManager] Two {label} clips are both named " +
                                 $"'{clip.name}' — the second one is unreachable.", this);
                continue;
            }

            table.Add(clip.name, clip);
        }

        return table;
    }

    // The voice pool. Cloned from sfxSource so whatever mixer group and 2D/3D
    // settings it has are inherited rather than re-specified here.
    void BuildVoices()
    {
        if (sfxSource == null) return;

        int count = Mathf.Max(1, sfxVoices);
        voices = new AudioSource[count];
        voiceClips = new AudioClip[count];

        for (int i = 0; i < count; i++)
        {
            var voice = gameObject.AddComponent<AudioSource>();
            voice.outputAudioMixerGroup = sfxSource.outputAudioMixerGroup;
            voice.spatialBlend = sfxSource.spatialBlend;
            voice.priority = sfxSource.priority;
            voice.bypassEffects = sfxSource.bypassEffects;
            voice.playOnAwake = false;
            voice.loop = false;
            voice.volume = 1f;   // level comes from the PlayOneShot argument
            voices[i] = voice;
        }
    }

    // Prefer a voice that's finished; fall back to the oldest one and cut it
    // off. Cutting a voice is better than dropping the new sound — the new one
    // is the one the player just caused.
    // Returns an INDEX rather than the source, because the caller has to write
    // the clip into the parallel voiceClips array and searching for the slot
    // afterwards would be a scan on a frame we're grading to the millisecond.
    // -1 means there is no voice pool at all.
    int NextVoice()
    {
        if (voices == null || voices.Length == 0) return -1;

        for (int i = 0; i < voices.Length; i++)
        {
            int slot = (nextVoice + i) % voices.Length;
            if (voices[slot] != null && !voices[slot].isPlaying)
            {
                nextVoice = (slot + 1) % voices.Length;
                return slot;
            }
        }

        // Everything is busy, so this is the recycle path. Stop() first: without
        // it PlayOneShot LAYERS onto the voice instead of taking it over, which
        // means the cap isn't a cap, and the pitch we're about to set would bend
        // the sound still ringing on it — the exact bug the pool exists to stop.
        int oldest = nextVoice;
        nextVoice = (nextVoice + 1) % voices.Length;
        if (voices[oldest] != null) voices[oldest].Stop();
        return oldest;
    }

    // ---- Lookup --------------------------------------------------------------

    AudioClip GetSFXClipByName(string name)
    {
        return Lookup(sfxByName, name, "SFX");
    }

    AudioClip GetMusicClipByName(string name)
    {
        return Lookup(musicByName, name, "music");
    }

    // A miss used to be completely silent — no sound, no error, so a typo in an
    // Inspector field looked exactly like a missing audio file or a broken mixer.
    // Saying so once turns a mystery into a one-line fix.
    AudioClip Lookup(Dictionary<string, AudioClip> table, string name, string label)
    {
        if (table == null || string.IsNullOrEmpty(name)) return null;

        if (table.TryGetValue(name, out AudioClip clip)) return clip;

        warnedNames ??= new HashSet<string>();
        if (warnedNames.Add(label + ":" + name))
        {
            Debug.LogWarning($"[AudioManager] No {label} clip named '{name}'. Check the " +
                             "spelling against the clip list — nothing will play.", this);
        }

        return null;
    }

    // ---- The one method that actually plays something ------------------------
    //
    // Every public Play* below is a thin wrapper over this. There used to be ten
    // near-identical bodies, which meant a fix like "set pitch before you play,
    // not after" had to be made ten times and was in fact made in only some.

    static void PlayOn(AudioSource source, AudioClip clip, float volume, float pitch, bool loop)
    {
        if (source == null || clip == null) return;

        source.clip = clip;
        source.volume = volume;
        source.pitch = pitch;
        source.loop = loop;
        source.Play();
    }

    // ---- SFX -----------------------------------------------------------------

    // Fire and forget on a pooled voice.
    public void PlaySFX(string name, float volume = 1f, float pitch = 1f)
    {
        AudioClip clip = GetSFXClipByName(name);
        if (clip == null) return;

        int slot = NextVoice();
        if (slot < 0) return;

        AudioSource voice = voices[slot];
        if (voice == null) return;

        // Pitch BEFORE play. The old version set it afterwards, so the value
        // landed on whatever sound happened to play next instead of this one.
        voice.pitch = pitch;
        voice.PlayOneShot(clip, volume * sfxVolume);
        voiceClips[slot] = clip;
    }

    public void PlaySFXPitch(string name, float volume = 1f, float minPitch = 0.9f, float maxPitch = 1.1f)
    {
        PlaySFX(name, volume, Random.Range(minPitch, maxPitch));
    }

    // Play on a caller-owned source — used when the sound belongs to an object
    // (the dog's bark) rather than to the game in general.
    public void PlaySFXFromSource(string name, AudioSource source, float volume = 1f, float pitch = 1f, bool loop = false)
    {
        PlayOn(source, GetSFXClipByName(name), volume * sfxVolume, pitch, loop);
    }

    public void PlaySFXFromSourcePitch(string name, AudioSource source, float volume = 1f, float minPitch = 0.9f, float maxPitch = 1.1f, bool loop = false)
    {
        PlaySFXFromSource(name, source, volume, Random.Range(minPitch, maxPitch), loop);
    }

    // One-shot on a caller-owned source: layers over whatever that source is
    // already playing instead of replacing it.
    //
    // CONTRACT: Unity multiplies a PlayOneShot by the source's own `.volume`, so
    // this only comes out right if the caller leaves that at 1. Mixing this with
    // PlaySFXFromSource on the SAME source doesn't — that one takes the source
    // over and writes the master level into `.volume`, so a one-shot layered on
    // top afterwards would be scaled by the master twice and come out
    // near-silent. Pick one API per source: PlaySFXFromSource for a sound that
    // owns the source (the bark loop), this for extras stacked on a source you
    // keep at 1.
    public void PlaySFXOneShotFromSource(string name, AudioSource source, float volume = 1f, float pitch = 1f)
    {
        AudioClip clip = GetSFXClipByName(name);
        if (clip == null || source == null) return;

        source.pitch = pitch;
        source.PlayOneShot(clip, volume * sfxVolume);
    }

    public void PlaySFXWithLoop(string name, float volume = 1f, float pitch = 1f)
    {
        loopTrackVolume = volume;   // remembered so SetSFXVolume can rescale it live
        PlayOn(sfxSource, GetSFXClipByName(name), volume * sfxVolume, pitch, true);
    }

    public void PlaySFXWithDelay(string name, float delay, AudioSource source = null, float volume = 1f, float pitch = 1f, bool loop = false)
    {
        if (delay <= 0f)
        {
            PlaySFXFromSource(name, source != null ? source : sfxSource, volume, pitch, loop);
            return;
        }

        StartCoroutine(PlaySFXAfterDelay(name, delay, source, volume, pitch, loop));
    }

    IEnumerator PlaySFXAfterDelay(string name, float delay, AudioSource source, float volume, float pitch, bool loop)
    {
        // Real time, not scaled: this game runs hitstop, and a sound cued to
        // land 200ms after a block should still land 200ms later rather than
        // stretching out with the slow-motion.
        yield return new WaitForSecondsRealtime(delay);
        PlaySFXFromSource(name, source != null ? source : sfxSource, volume, pitch, loop);
    }

    // Ends a looping sound. Null-guarded — the old version dereferenced the
    // source before checking it, so a destroyed emitter took the caller with it.
    public void StopSFXLoop(AudioSource source, bool stop = true)
    {
        if (source == null || !source.isPlaying) return;

        source.loop = false;
        if (stop) source.Stop();
    }

    public float GetClipLength(string clipName)
    {
        AudioClip clip = GetSFXClipByName(clipName);
        return clip != null ? clip.length : 0f;
    }

    // Checked against voiceClips rather than source.clip: PlayOneShot never
    // writes source.clip, so asking the source directly would report false for
    // every pooled one-shot — i.e. for almost everything the game plays.
    public bool IsSFXPlaying(string name)
    {
        AudioClip clip = GetSFXClipByName(name);
        if (clip == null) return false;

        if (sfxSource != null && sfxSource.isPlaying && sfxSource.clip == clip) return true;

        if (voices == null) return false;

        for (int i = 0; i < voices.Length; i++)
        {
            if (voices[i] != null && voices[i].isPlaying && voiceClips[i] == clip) return true;
        }

        return false;
    }

    // ---- Music ---------------------------------------------------------------

    // `volume` is this track's own level; the master from SetMusicVolume is
    // applied on top. Writing the argument straight to the source (as this used
    // to) meant starting any track silently threw away the player's setting.
    public void PlayMusic(string name, float volume = 0.3f, bool loop = true)
    {
        musicTrackVolume = volume;
        PlayOn(musicSource, GetMusicClipByName(name), volume * musicVolume, 1f, loop);
    }

    public void StopMusic()
    {
        if (musicSource != null) musicSource.Stop();
    }

    // Applied live, so dragging a slider fades the track that's already playing.
    public void SetMusicVolume(float volume)
    {
        musicVolume = Mathf.Clamp01(volume);
        if (musicSource != null) musicSource.volume = musicTrackVolume * musicVolume;
    }

    public float GetMusicVolume() => musicVolume;

    // ---- Global --------------------------------------------------------------

    public void StopSFX()
    {
        if (sfxSource != null) sfxSource.Stop();

        if (voices == null) return;

        foreach (var voice in voices)
            if (voice != null) voice.Stop();
    }

    public void StopAllAudio()
    {
        StopMusic();
        StopSFX();
    }

    // Scales every SFX played from here on. One-shots already in flight keep
    // their old level — they're over in a moment, and re-scaling a sound
    // mid-playback is more noticeable than letting it finish. A LOOP is the
    // exception: it could run for minutes, so a slider that didn't move it
    // would look broken.
    public void SetSFXVolume(float volume)
    {
        sfxVolume = Mathf.Clamp01(volume);

        if (sfxSource != null && sfxSource.loop && sfxSource.isPlaying)
            sfxSource.volume = loopTrackVolume * sfxVolume;
    }

    public float GetSFXVolume() => sfxVolume;
}
