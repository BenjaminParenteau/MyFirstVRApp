using System;
using System.Collections.Generic;
using System.IO;
using HighStakes.Environment.Audio;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Slot C's interface sounds: imports the clips that tools/audio/generate_ui_audio.py writes into
/// Assets/Content/UI/Audio/ and writes CueSet_UI, which the Soundscape finds at load. Every ui. cue is 2D (it belongs
/// to the player, not the room) and on the Sfx bus. Variants of a cue are &lt;id&gt;_2.wav, &lt;id&gt;_3.wav, ...
/// </summary>
public static class UiAudioBuilder
{
    const string Clips = "Assets/Content/UI/Audio";
    const string SetPath = "Assets/Content/UI/Resources/Audio/CueSet_UI.asset";

    [MenuItem("High Stakes/Audio/Build UI Audio")]
    public static void Build()
    {
        AssetDatabase.Refresh();   // pick up wavs the generator just wrote, before Unity has noticed them
        var cues = new List<SoundCue>
        {
            Cue("ui.press", 0.55f, 0.3f),
            Cue("ui.press.deny", 0.5f, 0.25f),
            Cue("ui.notebook.open", 0.55f, 0.25f),
            Cue("ui.notebook.close", 0.5f, 0.25f),
            Cue("ui.notebook.page", 0.45f, 0.4f),
            Cue("ui.notebook.item", 0.5f, 0.3f),
            Cue("ui.lead.written", 0.4f, 0.3f),
            Cue("ui.watch.raise", 0.3f, 0.25f),
            // Musical cues: just enough jitter (0.1 semitone) that a repeat isn't identical, not enough to sound out of tune
            Cue("ui.watch.alert", 0.45f, 0.1f),
            Cue("ui.travel", 0.55f, 0.1f),
            Cue("ui.start.select", 0.5f, 0.2f),
            Cue("ui.start.confirm", 0.6f, 0.1f),
            Cue("ui.tier.up", 0.7f, 0.1f),
            Cue("ui.bubble", 0.4f, 0.3f),
        };

        string folder = Path.GetDirectoryName(SetPath).Replace('\\', '/');
        if (!AssetDatabase.IsValidFolder(folder))
        {
            Directory.CreateDirectory(folder);
            AssetDatabase.Refresh();
        }
        var set = AssetDatabase.LoadAssetAtPath<SoundCueSet>(SetPath);
        if (!set)
        {
            set = ScriptableObject.CreateInstance<SoundCueSet>();
            AssetDatabase.CreateAsset(set, SetPath);
        }
        set.slot = "C";
        set.cues = cues.ToArray();
        EditorUtility.SetDirty(set);
        AssetDatabase.SaveAssets();
        Debug.Log($"[UI Audio] Built {cues.Count} interface cues in {SetPath}.");
    }

    /// <param name="pitchJitter">Semitones of random pitch per firing, so a cue with one clip never repeats identically.</param>
    static SoundCue Cue(string id, float volume, float pitchJitter = 0f) => new SoundCue
    {
        id = id,
        clips = Load(id),
        bus = SoundBus.Sfx,
        volume = volume,
        pitchJitter = pitchJitter,
        spatial = false,
        loop = false,
    };

    /// <summary>&lt;id&gt;.wav, then &lt;id&gt;_2.wav, &lt;id&gt;_3.wav ... for as long as they exist.</summary>
    static AudioClip[] Load(string id)
    {
        var clips = new List<AudioClip> { Import($"{Clips}/{id}.wav") };
        for (int i = 2; File.Exists($"{Clips}/{id}_{i}.wav"); i++)
            clips.Add(Import($"{Clips}/{id}_{i}.wav"));
        return clips.ToArray();
    }

    static AudioClip Import(string path)
    {
        if (!AssetDatabase.LoadAssetAtPath<AudioClip>(path))
            throw new InvalidOperationException($"Missing UI clip {path}. Run tools/audio/generate_ui_audio.py.");
        AudioImport.Apply(path, AudioImport.Kind.OneShot);
        return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
    }
}
