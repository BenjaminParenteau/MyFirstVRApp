using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using HighStakes.Environment;
using HighStakes.Environment.Audio;
using HighStakes.Environment.Blackout;
using HighStakes.TableGames;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using Object = UnityEngine.Object;

/// <summary>
/// Plays MVP_Main for real and checks the sound system and the blackout end to end: every slot's cues are found,
/// the start screen and each area play their beds, a button press clicks exactly once, a door swap keeps the shared
/// fade quad up while the next area loads, and a blackout goes properly dark and gives every light back, including
/// in an area the player walked into while it was dark. That last one is the bug the mode's own comments call
/// game-over: a casino left permanently dark.
/// <para>
/// What it can't check: how anything sounds, and the parts driven by a headset (sonar button, breathing level in a
/// real room). Writes Logs/AudioQA/play-check.txt (Temp/ is deleted on a clean batch shutdown).
/// </para>
/// Headless: <c>-executeMethod AudioPlayCheck.RunBatch</c> (exits 1 on a failure).
/// </summary>
[InitializeOnLoad]
public static class AudioPlayCheck
{
    const string Pending = "Audio.PlayCheck";
    const string MainPath = "Assets/Scenes/MVP/MVP_Main.unity";
    const string ResultPath = "Logs/AudioQA/play-check.txt";
    const double BudgetSeconds = 300;

    static readonly List<string> lines = new List<string>();
    static IEnumerator script;
    static double deadline;
    static bool failed;

    // Captured from inside SceneFlow's swap: was the black quad up at the moment the next area loaded?
    static readonly List<(string Scene, bool QuadUp)> loads = new List<(string, bool)>();
    static Renderer quad;

    static AudioPlayCheck()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (!SessionState.GetBool(Pending, false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                lines.Clear();
                loads.Clear();
                failed = false;
                deadline = EditorApplication.timeSinceStartup + BudgetSeconds;
                script = Run_();
                SceneManager.sceneLoaded += OnSceneLoaded;
                EditorApplication.update += Tick;
            }
            else if (state == PlayModeStateChange.EnteredEditMode)
            {
                SessionState.SetBool(Pending, false);
            }
        };
    }

    [MenuItem("High Stakes/Audio/Run Audio Play Check")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Begin();
    }

    /// <summary>Batch entry point.</summary>
    public static void RunBatch() => Begin();

    static void Begin()
    {
        SessionState.SetBool(Pending, true);
        EditorSceneManager.OpenScene(MainPath);
        EditorApplication.isPlaying = true;
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode == LoadSceneMode.Additive) loads.Add((scene.name, quad != null && quad.enabled));
    }

    static void Tick()
    {
        bool done;
        try
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new Exception($"ran out of the {BudgetSeconds} s budget");
            done = !script.MoveNext();
        }
        catch (Exception e)
        {
            Fail("stopped: " + e.Message);
            done = true;
        }
        if (done) Finish();
    }

    // ------------------------------------------------------------------------------------------------ the script

    static IEnumerator Run_()
    {
        foreach (var w in Wait(() => Soundscape.Instance != null && SceneFlow.Instance != null, "Soundscape and SceneFlow")) yield return w;
        var flow = SceneFlow.Instance;
        quad = new SerializedObject(flow).FindProperty("fade").objectReferenceValue as Renderer;
        Check(quad != null, "SceneFlow has its ScreenFade quad");

        int sets = Resources.LoadAll<SoundCueSet>("Audio").Length;
        Check(sets >= 3, $"cue sets discovered at runtime across slots: {sets}");
        foreach (var id in new[] { "ui.press", "sec.breaker.throw", "amb.casino_floor", "dark.beacon" })
            Check(Soundscape.Has(id), $"cue '{id}' resolves");
        Check(BlackoutMode.Instance != null, "BlackoutMode is in MVP_Main");

        // The start screen: its own tune, nothing loaded yet.
        foreach (var w in Wait(() => BedPlaying("Music", "MUS_Lobby"), "the start screen's music bed")) yield return w;
        Check(true, "start screen plays mus.lobby");

        // A button whose listeners make no sound clicks once (ui.press); one whose listener has its own cue doesn't add it.
        var bare = MakeButton("Check_BareButton");
        int before = Soundscape.PlayCount;
        Press(bare);
        Check(Soundscape.PlayCount == before + 1 && Playing("ui.press"), "a silent button plays the ui.press click, once");
        var own = MakeButton("Check_OwnCueButton");
        own.Pressed.AddListener(() => Soundscape.Play("ui.notebook.page"));
        yield return null;
        before = Soundscape.PlayCount;
        Press(own);
        Check(Soundscape.PlayCount == before + 1, "a button with its own cue plays only that one (no click on top)");

        // Into the casino.
        Object.FindFirstObjectByType<HighStakes.UI.StartScreen>().StartNight();
        foreach (var w in Wait(() => !flow.Busy && flow.CurrentScene == "MVP_Casino", "the casino to load")) yield return w;
        foreach (var w in Wait(() => BedPlaying("Music", "MUS_Floor") && BedPlaying("Ambience", "AMB_CasinoFloor"), "the casino's beds")) yield return w;
        Check(true, "the casino plays mus.floor and amb.casino_floor");
        foreach (var w in WaitSeconds(3)) yield return w;               // let the crossfade from the lobby finish
        foreach (var w in MeasureBeds(v => casinoDb = v)) yield return w;

        // A door swap with the blackout system installed: the quad must still be up when the next area loads.
        foreach (var w in Go(flow, "MVP_VIP", "VIP_HallStart")) yield return w;
        var vip = Lighting();
        Check(Playing("env.door.close"), "arriving through a door plays env.door.close");
        Check(BedPlaying("Ambience", "AMB_Vip"), "the VIP lounge plays amb.vip");
        foreach (var w in WaitSeconds(3)) yield return w;
        float vipDb = 0f;
        foreach (var w in MeasureBeds(v => vipDb = v)) yield return w;
        // The casino floor used to come out around -13 dBFS, 7 dB over the lounge and loud enough to bury the Guide
        // (beds were peak-normalised, so the dense crowd bed carried far more energy than the rest).
        Check(casinoDb <= MaxBedDb && vipDb <= MaxBedDb && Mathf.Abs(casinoDb - vipDb) <= MaxBedSpreadDb,
              $"the background mix sits under the Guide and the rooms are balanced: casino {casinoDb:0.0} dBFS, " +
              $"VIP {vipDb:0.0} dBFS (each at most {MaxBedDb}, within {MaxBedSpreadDb} dB of each other)");
        foreach (var w in Go(flow, "MVP_Casino", "Casino_VIP")) yield return w;
        var casino = Lighting();
        Check(loads.Count >= 2 && loads.All(l => l.QuadUp),
              "the fade quad was up at every area load (" + string.Join(", ", loads.Select(l => $"{l.Scene}:{(l.QuadUp ? "up" : "DOWN")}")) + ")");

        // Blackout in the casino.
        BlackoutMode.Begin("audio play check");
        foreach (var w in Wait(() => BlackoutMode.IsDark, "the lights to go out")) yield return w;
        var dark = Lighting();
        Check(dark.Lightmapped == 0 && dark.Ambient == Color.black && dark.LitLights == 0 && !dark.Skybox,
              $"dark is dark: lightmapped renderers {dark.Lightmapped}, ambient {dark.Ambient}, lit lights {dark.LitLights}, skybox {dark.Skybox}");
        Check(quad == null || !quad.enabled, "the quad is clear again once fully dark (the world itself is black)");

        var origin = Object.FindFirstObjectByType<XROrigin>();
        var head = origin.Camera.transform;
        var breathMask = new SerializedObject(Object.FindFirstObjectByType<BlackoutBreath>()).FindProperty("solid").intValue;
        var own_ = Physics.OverlapSphere(head.position, 0.9f, breathMask, QueryTriggerInteraction.Ignore)
            .Where(c => c.transform.IsChildOf(origin.transform)).Select(c => c.name).ToArray();
        Check(own_.Length == 0, "the breathing's 'crowded' test doesn't count the player's own rig" +
                                (own_.Length > 0 ? ": " + string.Join(", ", own_) : ""));

        // Walk into another area in the dark: it must arrive dark, and come back lit afterwards.
        foreach (var w in Go(flow, "MVP_VIP", "VIP_HallStart")) yield return w;
        foreach (var w in Settle(3)) yield return w;
        var vipDark = Lighting();
        Check(vipDark.Lightmapped == 0 && vipDark.Ambient == Color.black && vipDark.LitLights == 0,
              $"an area entered mid-blackout is dark too: lightmapped renderers {vipDark.Lightmapped}, ambient {vipDark.Ambient}, lit lights {vipDark.LitLights}");

        BlackoutMode.End();
        foreach (var w in Wait(() => BlackoutMode.Stage == BlackoutStage.Off, "the power to come back")) yield return w;
        var back = Lighting();
        Check(back.Lightmaps == vip.Lightmaps && back.Lightmapped == vip.Lightmapped && back.Ambient == vip.Ambient
              && back.LitLights == vip.LitLights && back.Skybox == vip.Skybox,
              $"the lights come back in the room walked into in the dark: lightmaps {back.Lightmaps}/{vip.Lightmaps}, " +
              $"lightmapped renderers {back.Lightmapped}/{vip.Lightmapped}, " +
              $"ambient {back.Ambient}/{vip.Ambient}, lit lights {back.LitLights}/{vip.LitLights}");
        Check(quad == null || !quad.enabled, "the fade quad isn't left over the view after power-up");

        foreach (var w in Go(flow, "MVP_Casino", "Casino_VIP")) yield return w;
        var casinoAgain = Lighting();
        Check(casinoAgain.Lightmaps == casino.Lightmaps && casinoAgain.Lightmapped == casino.Lightmapped
              && casinoAgain.Ambient == casino.Ambient && casinoAgain.LitLights == casino.LitLights,
              $"and the casino is exactly as lit as before the blackout: lightmaps {casinoAgain.Lightmaps}/{casino.Lightmaps}, " +
              $"lightmapped renderers {casinoAgain.Lightmapped}/{casino.Lightmapped}, lit lights {casinoAgain.LitLights}/{casino.LitLights}");
    }

    // ------------------------------------------------------------------------------------------------ helpers

    /// <summary>The Guide's lines sit around -18 dBFS; the beds must stay well under him.</summary>
    const float MaxBedDb = -22f;
    const float MaxBedSpreadDb = 4f;
    static float casinoDb;

    /// <summary>
    /// The listener's actual output over two seconds with only the music and ambience beds audible (the Guide,
    /// loops and one-shots muted meanwhile), in dBFS RMS.
    /// </summary>
    static IEnumerable MeasureBeds(Action<float> result)
    {
        var others = Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None)
            .Where(a => !a.mute && !a.name.StartsWith("Music_") && !a.name.StartsWith("Ambience_")).ToArray();
        foreach (var a in others) a.mute = true;
        var data = new float[4096];
        double sum = 0;
        long n = 0;
        double until = EditorApplication.timeSinceStartup + 2.0;
        while (EditorApplication.timeSinceStartup < until)
        {
            AudioListener.GetOutputData(data, 0);
            foreach (var x in data) sum += x * x;
            n += data.Length;
            yield return null;
        }
        foreach (var a in others) if (a != null) a.mute = false;
        float rms = n > 0 ? (float)Math.Sqrt(sum / n) : 0f;
        result(20f * Mathf.Log10(Mathf.Max(rms, 1e-6f)));
    }

    static IEnumerable WaitSeconds(double seconds)
    {
        double until = EditorApplication.timeSinceStartup + seconds;
        while (EditorApplication.timeSinceStartup < until) yield return null;
    }

    static IEnumerable Go(SceneFlow flow, string scene, string arrival)
    {
        Check(flow.Go(scene, arrival), $"SceneFlow accepts the trip to {scene}");
        foreach (var w in Wait(() => !flow.Busy && flow.CurrentScene == scene, $"{scene} to load")) yield return w;
        foreach (var w in Settle(2)) yield return w;
    }

    static IEnumerable Wait(Func<bool> condition, string what, double seconds = 45)
    {
        double until = EditorApplication.timeSinceStartup + seconds;
        while (!condition())
        {
            if (EditorApplication.timeSinceStartup > until) throw new Exception($"waited {seconds} s for {what}");
            yield return null;
        }
    }

    static IEnumerable Settle(int frames)
    {
        for (int i = 0; i < frames; i++) yield return null;
    }

    struct Snapshot
    {
        public int Lightmaps;      // entries in Unity's global lightmap list
        public int Lightmapped;    // renderers currently drawing with a lightmap
        public Color Ambient;
        public int LitLights;
        public bool Skybox;
    }

    static Snapshot Lighting() => new Snapshot
    {
        Lightmaps = LightmapSettings.lightmaps?.Length ?? 0,
        Lightmapped = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).Count(r => r.lightmapIndex >= 0 && r.lightmapIndex < 0xFFFE),
        Ambient = RenderSettings.ambientMode == UnityEngine.Rendering.AmbientMode.Flat ? RenderSettings.ambientLight : RenderSettings.ambientSkyColor,
        LitLights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Count(l => l.enabled),
        Skybox = RenderSettings.skybox != null,
    };

    static bool BedPlaying(string bus, string clip) =>
        Soundscape.Instance.GetComponentsInChildren<AudioSource>()
            .Any(s => s.name.StartsWith(bus + "_") && s.isPlaying && s.clip != null && s.clip.name == clip);

    // A one-shot cue is "playing" if a pooled source is playing one of its clips.
    static bool Playing(string cueId) =>
        Soundscape.Instance.GetComponentsInChildren<AudioSource>()
            .Any(s => s.name.StartsWith("OneShot_") && s.isPlaying && s.clip != null && ClipsOf(cueId).Contains(s.clip.name));

    static HashSet<string> ClipsOf(string cueId)
    {
        foreach (var set in Resources.LoadAll<SoundCueSet>("Audio"))
            foreach (var cue in set.cues ?? Array.Empty<SoundCue>())
                if (cue != null && cue.id == cueId)
                    return new HashSet<string>(cue.clips.Where(c => c != null).Select(c => c.name));
        return new HashSet<string>();
    }

    static XRInteractionManager manager;
    static XRDirectInteractor hand;

    static PressableButton MakeButton(string name)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.position = new Vector3(0f, -50f, 0f);
        go.AddComponent<XRSimpleInteractable>();
        return go.AddComponent<PressableButton>();
    }

    static void Press(PressableButton button)
    {
        if (manager == null) manager = Object.FindFirstObjectByType<XRInteractionManager>();
        if (hand == null)
        {
            hand = new GameObject("Check_Hand").AddComponent<XRDirectInteractor>();
            hand.interactionManager = manager;
        }
        var target = button.GetComponent<XRSimpleInteractable>();
        manager.SelectEnter((IXRSelectInteractor)hand, (IXRSelectInteractable)target);
        manager.SelectExit((IXRSelectInteractor)hand, (IXRSelectInteractable)target);
    }

    static void Check(bool ok, string what)
    {
        lines.Add((ok ? "  PASS  " : "  FAIL  ") + what);
        if (!ok) failed = true;
    }

    static void Fail(string what)
    {
        lines.Add("  FAIL  " + what);
        failed = true;
    }

    static void Finish()
    {
        EditorApplication.update -= Tick;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        int pass = lines.Count(l => l.StartsWith("  PASS"));
        var sb = new StringBuilder();
        sb.AppendLine($"[Audio Play Check] {(failed ? "FAIL" : "PASS")}: {pass} of {lines.Count} checks passed ({DateTime.Now:yyyy-MM-dd HH:mm})");
        foreach (var l in lines) sb.AppendLine(l);
        string text = sb.ToString();
        Directory.CreateDirectory(Path.GetDirectoryName(ResultPath));
        File.WriteAllText(ResultPath, text);
        if (failed) Debug.LogError(text);
        else Debug.Log(text);

        EditorApplication.isPlaying = false;
        if (Application.isBatchMode) EditorApplication.Exit(failed ? 1 : 0);
    }
}
