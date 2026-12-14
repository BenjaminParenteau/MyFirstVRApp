using System.Collections.Generic;
using System.IO;
using HighStakes.Environment;
using HighStakes.Environment.Audio;
using HighStakes.Environment.Blackout;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Puts the sound system into MVP_Main and builds Slot D's own cue set. Re-running replaces what it added;
/// <see cref="WorldBuilder"/>.BuildMain calls <see cref="AddTo"/> too, so a world rebuild never drops the audio.
/// <para>
/// This is the <b>gate</b> the other three slots were waiting on: once this has run, A, B and C can each build
/// their own cue set and call <c>Soundscape.PlayAt(...)</c> from their own files, touching nothing of anyone
/// else's. Their builders call <see cref="AudioImport"/> rather than copying import settings.
/// </para>
/// Slot D's clips come from <c>python tools/audio/generate_environment_audio.py</c>; this menu imports whatever
/// is there and is happy with none of it existing yet.
/// </summary>
public static class AudioBuilder
{
    const string MainPath = "Assets/Scenes/MVP/MVP_Main.unity";
    const string RootName = "Soundscape";

    /// <summary>Slot D's generated clips.</summary>
    const string ClipFolder = "Assets/Content/Environment/Audio";

    /// <summary>Slot D's cue set. Must be under a Resources/Audio folder — that is how the game finds it.</summary>
    const string SetPath = "Assets/Content/Environment/Resources/Audio/CueSet_Environment.asset";

    [MenuItem("High Stakes/Audio/Build Soundscape")]
    public static void Build()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        int imported = ImportClips();
        var set = BuildCueSet();

        var scene = EditorSceneManager.OpenScene(MainPath, OpenSceneMode.Single);
        AddTo(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();

        Debug.Log($"[Audio] MVP_Main has the Soundscape. Slot D cue set: {set.cues.Length} cue(s), " +
                  $"{imported} clip(s) (re)imported.\n" +
                  "Other slots: build your own cue set from your own menu and call Soundscape.PlayAt(...) — " +
                  "see docs/milestone6/ for your brief. Then run High Stakes > Audio > Validate Cues.");
    }

    /// <summary>Batch entry point (-executeMethod AudioBuilder.BuildBatch).</summary>
    public static void BuildBatch()
    {
        ImportClips();
        BuildCueSet();
        var scene = EditorSceneManager.OpenScene(MainPath, OpenSceneMode.Single);
        AddTo(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
    }

    /// <summary>
    /// Add (or replace) the Soundscape object and the blackout mode in a scene. Called by WorldBuilder.BuildMain
    /// as well, so a world rebuild never drops the audio.
    /// </summary>
    public static void AddTo(Scene scene)
    {
        foreach (var root in scene.GetRootGameObjects())
            if (root.name == RootName) Object.DestroyImmediate(root);

        var holder = new GameObject(RootName);
        SceneManager.MoveGameObjectToScene(holder, scene);
        holder.AddComponent<Soundscape>();

        // The sound of the world: footsteps for the player, looping emitters for the building. Both find the
        // rig and the loaded area at runtime, so neither puts anything in the rig prefab or an area scene.
        holder.AddComponent<FootstepAudio>();
        holder.AddComponent<SoundEmitters>();

        // The blackout mode and its two player-facing aids. All on MVP_Main, so they survive area swaps and
        // nothing is added to any area scene (StyleGuide §11, rule 1).
        var blackout = holder.AddComponent<BlackoutMode>();
        holder.AddComponent<SonarPing>();
        holder.AddComponent<BlackoutProximity>();
        holder.AddComponent<BlackoutBreath>();
        holder.AddComponent<BlackoutTrigger>();
        holder.AddComponent<BlackoutRun>();

        // Share SceneFlow's black quad rather than adding a second one — same as TeleportBlink. The quad masks
        // the lighting teardown; without it, killing the lightmaps pops visibly.
        var flow = Object.FindFirstObjectByType<SceneFlow>();
        if (flow != null)
        {
            var fade = new SerializedObject(flow).FindProperty("fade").objectReferenceValue;
            var so = new SerializedObject(blackout);
            so.FindProperty("fade").objectReferenceValue = fade;
            so.ApplyModifiedPropertiesWithoutUndo();
            if (fade == null)
                Debug.LogWarning("[Audio] SceneFlow has no ScreenFade quad; the blackout transition will pop.");
        }
        else
        {
            Debug.LogWarning("[Audio] No SceneFlow in the scene; the blackout transition will pop.");
        }
    }

    /// <summary>
    /// Import every wav in Slot D's audio folder with the right settings for what it is. Returns how many
    /// actually changed. Other slots do the same for their own folder — call
    /// <see cref="AudioImport.Apply"/>, don't duplicate the settings.
    /// </summary>
    static int ImportClips()
    {
        AssetDatabase.Refresh();   // the generator writes wavs behind Unity's back; import them before looking
        if (!Directory.Exists(ClipFolder))
        {
            Debug.Log($"[Audio] No clips yet at {ClipFolder} — run " +
                      "'python tools/audio/generate_environment_audio.py' to synthesise them. " +
                      "The system works without them; areas are just silent.");
            return 0;
        }

        int changed = 0;
        foreach (var path in Directory.GetFiles(ClipFolder, "*.wav", SearchOption.AllDirectories))
        {
            string assetPath = path.Replace('\\', '/');
            if (AudioImport.Apply(assetPath, AudioImport.KindFor(Path.GetFileNameWithoutExtension(assetPath))))
                changed++;
        }
        return changed;
    }

    /// <summary>
    /// Create or update Slot D's cue set from the clips on disk, preserving any hand-tuned values on cues that
    /// already exist (so re-running the builder never undoes a volume someone set in the Inspector).
    /// </summary>
    static SoundCueSet BuildCueSet()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SetPath));

        var set = AssetDatabase.LoadAssetAtPath<SoundCueSet>(SetPath);
        if (set == null)
        {
            set = ScriptableObject.CreateInstance<SoundCueSet>();
            set.slot = "D";
            AssetDatabase.CreateAsset(set, SetPath);
        }
        set.slot = "D";

        var existing = new Dictionary<string, SoundCue>();
        if (set.cues != null)
            foreach (var cue in set.cues)
                if (cue != null && !string.IsNullOrEmpty(cue.id)) existing[cue.id] = cue;

        var built = new List<SoundCue>();
        foreach (var spec in Specs)
        {
            var clips = LoadClips(spec.ClipNames);
            if (clips.Count == 0) continue;                      // not generated yet — skip, don't add a silent cue

            if (!existing.TryGetValue(spec.Id, out var cue))
            {
                cue = new SoundCue { id = spec.Id };
                cue.bus = spec.Bus;
                cue.volume = spec.Volume;
                cue.pitchJitter = spec.Jitter;
                cue.spatial = spec.Spatial;
                cue.minDistance = spec.MinDistance;
                cue.maxDistance = spec.MaxDistance;
                cue.loop = spec.Loop;
            }
            cue.clips = clips.ToArray();                          // clips always refreshed; tuning preserved
            built.Add(cue);
        }

        set.cues = built.ToArray();
        EditorUtility.SetDirty(set);
        AssetDatabase.SaveAssets();
        return set;
    }

    static List<AudioClip> LoadClips(string[] names)
    {
        var clips = new List<AudioClip>();
        foreach (var name in names)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{ClipFolder}/{name}.wav");
            if (clip != null) clips.Add(clip);
        }
        return clips;
    }

    struct Spec
    {
        public string Id;
        public string[] ClipNames;
        public SoundBus Bus;
        public float Volume;
        public float Jitter;
        public bool Spatial;
        public float MinDistance;
        public float MaxDistance;
        public bool Loop;
    }

    static Spec Bed(string id, string clip, SoundBus bus) => new Spec
    {
        Id = id, ClipNames = new[] { clip }, Bus = bus, Volume = 1f, Jitter = 0f,
        Spatial = false, MinDistance = 1f, MaxDistance = 500f, Loop = true,
    };

    /// <summary>A non-positioned one-shot: UI, or anything that happens "inside" the player.</summary>
    static Spec TwoD(string id, string[] clips, SoundBus bus, float volume = 1f, float jitter = 0.3f) => new Spec
    {
        Id = id, ClipNames = clips, Bus = bus, Volume = volume, Jitter = jitter,
        Spatial = false, MinDistance = 1f, MaxDistance = 500f, Loop = false,
    };

    /// <summary>A positioned looping emitter (a hum, a beacon, a wheel).</summary>
    static Spec Loop3D(string id, string clip, SoundBus bus, float volume = 1f,
                       float min = 1f, float max = 18f) => new Spec
    {
        Id = id, ClipNames = new[] { clip }, Bus = bus, Volume = volume, Jitter = 0f,
        Spatial = true, MinDistance = min, MaxDistance = max, Loop = true,
    };

    static Spec OneShot(string id, string[] clips, float volume = 1f, float jitter = 0.5f,
                        float min = 0.6f, float max = 18f) => new Spec
    {
        Id = id, ClipNames = clips, Bus = SoundBus.Sfx, Volume = volume, Jitter = jitter,
        Spatial = true, MinDistance = min, MaxDistance = max, Loop = false,
    };

    /// <summary>
    /// Slot D's cues. Ids are <c>mus.</c>/<c>amb.</c>/<c>env.</c>/<c>dark.</c> only — other slots' cues go in
    /// their own sets. A cue whose clips don't exist yet is simply skipped, so this list can run ahead of the
    /// generator script.
    /// </summary>
    static readonly Spec[] Specs =
    {
        // music beds, crossfaded by area (SoundscapeLogic.BedsFor)
        Bed("mus.floor",  "MUS_Floor",    SoundBus.Music),
        Bed("mus.tense",  "MUS_Tense",    SoundBus.Music),
        Bed("mus.vault",  "MUS_Vault",    SoundBus.Music),
        Bed("mus.lobby",  "MUS_Lobby",    SoundBus.Music),
        Bed("mus.blackout", "MUS_Blackout", SoundBus.Music),

        // room tones — the "map" the blackout mode navigates by
        Bed("amb.casino_floor",  "AMB_CasinoFloor",  SoundBus.Ambience),
        Bed("amb.vip",           "AMB_Vip",          SoundBus.Ambience),
        Bed("amb.hallway",       "AMB_Hallway",      SoundBus.Ambience),
        Bed("amb.back_of_house", "AMB_BackOfHouse",  SoundBus.Ambience),
        Bed("amb.vault",         "AMB_Vault",        SoundBus.Ambience),

        // amb.street is the one "bed" that isn't one: SoundscapeLogic.BedsFor never selects it, because the
        // street is the city heard through the entrance glass and has to fall away as the player walks in. So it
        // is a wide positioned loop that SoundEmitters hangs on the casino's glass, and its clip is named
        // SFX_*_Loop rather than AMB_* so AudioImport.KindFor forces it to mono — a stereo clip on a positioned
        // source is double the memory for nothing (§11).
        Loop3D("amb.street", "SFX_StreetGlass_Loop", SoundBus.Ambience, 0.8f, 4f, 30f),

        // footsteps: four variants each, so walking never sounds like a drum machine
        OneShot("env.step.carpet",   new[] { "SFX_StepCarpet_1", "SFX_StepCarpet_2", "SFX_StepCarpet_3", "SFX_StepCarpet_4" }, 0.5f, 1.2f, 0.4f, 8f),
        OneShot("env.step.wood",     new[] { "SFX_StepWood_1", "SFX_StepWood_2", "SFX_StepWood_3", "SFX_StepWood_4" }, 0.55f, 1.2f, 0.4f, 10f),
        OneShot("env.step.concrete", new[] { "SFX_StepConcrete_1", "SFX_StepConcrete_2", "SFX_StepConcrete_3", "SFX_StepConcrete_4" }, 0.6f, 1.2f, 0.4f, 12f),
        OneShot("env.step.tile",     new[] { "SFX_StepTile_1", "SFX_StepTile_2", "SFX_StepTile_3", "SFX_StepTile_4" }, 0.6f, 1.2f, 0.4f, 12f),
        OneShot("env.step.metal",    new[] { "SFX_StepMetal_1", "SFX_StepMetal_2", "SFX_StepMetal_3", "SFX_StepMetal_4" }, 0.6f, 1.2f, 0.4f, 12f),

        // The building's own looping emitters, attached at runtime by SoundEmitters — never placed in a scene.
        // Tight radii on purpose: these are landmarks you can walk towards in the dark, so they have to stop
        // being audible before you reach the next one.
        // env.ac (the back-of-house ceiling vent) was removed 2026-12-14: reported as over-stimulating, and a
        // continuous broadband loop is the wrong thing to hang over a room the player stands and reads notes in.
        Loop3D("env.chandelier", "SFX_Chandelier_Loop", SoundBus.Ambience, 0.3f, 1f, 7f),
        Loop3D("env.pipe.drip",  "SFX_PipeDrip_Loop",   SoundBus.Ambience, 0.6f, 0.5f, 11f),

        // doors and travel
        OneShot("env.door.open",       new[] { "SFX_DoorOpen" }, 0.8f, 0.3f, 0.8f, 14f),
        OneShot("env.door.close",      new[] { "SFX_DoorClose" }, 0.8f, 0.3f, 0.8f, 14f),
        OneShot("env.teleport.arrive", new[] { "SFX_TeleportArrive" }, 0.5f, 0.2f),
        // Fast travel is the watch talking to the player, not something in the room, so these are 2D — the same
        // reasoning that keeps the Guide 2D. FastTravel plays them with Soundscape.Play.
        TwoD("env.travel.depart", new[] { "SFX_TravelDepart" }, SoundBus.Sfx, 0.6f, 0f),
        TwoD("env.travel.arrive", new[] { "SFX_TravelArrive" }, SoundBus.Sfx, 0.6f, 0f),

        // the blackout mode's own cues
        OneShot("dark.power.down",        new[] { "SFX_PowerDown" }, 1f, 0f, 1f, 40f),
        OneShot("dark.power.up",          new[] { "SFX_PowerUp" }, 1f, 0f, 1f, 40f),
        // 2D: the click the player makes themselves, so it must not pan when they turn their head.
        // Three variants and a little jitter: on a 1.5 s cooldown this fires dozens of times in one crossing,
        // and an identical click every time is the surest way to break the illusion that the player is the one
        // making the sound.
        TwoD("dark.sonar.ping", new[] { "SFX_SonarPing_1", "SFX_SonarPing_2", "SFX_SonarPing_3" },
             SoundBus.Sfx, 0.7f, 0.12f),

        // The player's own breathing — the one cue that comes from inside them rather than from the room.
        TwoD("dark.breath.in",  new[] { "SFX_BreathIn_1", "SFX_BreathIn_2", "SFX_BreathIn_3" }, SoundBus.Sfx, 0.5f, 0.35f),
        TwoD("dark.breath.out", new[] { "SFX_BreathOut_1", "SFX_BreathOut_2", "SFX_BreathOut_3" }, SoundBus.Sfx, 0.45f, 0.35f),

        OneShot("dark.sonar.return.soft", new[] { "SFX_SonarReturnSoft" }, 0.6f, 0.8f, 0.5f, 20f),
        OneShot("dark.sonar.return.hard", new[] { "SFX_SonarReturnHard" }, 0.6f, 0.8f, 0.5f, 20f),

        // "That was one of them", for the scored run. 2D: the run telling the player something, not a thing in
        // the room — and its own cue rather than a borrowed one, because a reused sound in the dark is a
        // misunderstanding waiting to happen.
        TwoD("dark.objective", new[] { "SFX_Objective" }, SoundBus.Sfx, 0.6f, 0.05f),

        // Proximity rides on the player's head, so its minDistance is wide enough that it never attenuates —
        // it is modulated by BlackoutProximity instead, through the loop handle.
        // The _Loop suffix is load-bearing: AudioImport.KindFor reads it and imports these compressed-in-memory
        // as looping emitters instead of decompress-on-load one-shots.
        Loop3D("dark.proximity", "SFX_Proximity_Loop", SoundBus.Sfx, 0.35f, 2f, 12f),

        // The objective beacon: how a blind player finds the way out at all.
        Loop3D("dark.beacon", "SFX_Beacon_Loop", SoundBus.Ambience, 0.7f, 1.5f, 25f),
    };
}
