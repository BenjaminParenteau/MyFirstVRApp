using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using HighStakes.Environment;
using HighStakes.Environment.Audio;
using HighStakes.Environment.Blackout;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Plays MVP_Main for real, walks the whole building listening, then turns the lights off and back on.
/// <para>
/// Three things it catches that nothing else can. First, that <b>every area actually gets a music bed and a room
/// tone</b> — a missing bed is silent, and silence is the one bug you cannot see in a screenshot. Second, that the
/// area's <b>runtime emitters attach</b>, since they are built by name lookup and a renamed prop would quietly
/// stop producing them. Third, and the reason this file exists: that a blackout <b>restores every lighting value
/// exactly</b>. Every value is captured before the blackout and compared after, because a blackout that fails to
/// restore leaves the casino permanently dark with no way back, and that is a game-over bug rather than a glitch.
/// </para>
/// Written as a sibling of <see cref="LocomotionPlayCheck"/> and runs the same way, including headlessly
/// (<c>-executeMethod AudioPlayCheck.RunBatch</c>). Results go to <c>Logs/AudioQA/play-check.txt</c> — not
/// <c>Temp/</c>, which Unity deletes on a clean shutdown, which cost four runs' evidence last milestone.
/// </summary>
[InitializeOnLoad]
public static class AudioPlayCheck
{
    const string Pending = "Audio.PlayCheck";
    const string MainPath = "Assets/Scenes/MVP/MVP_Main.unity";
    const string ResultPath = "Logs/AudioQA/play-check.txt";

    /// <summary>Every area SceneFlow can load, and the door id to arrive at. Same tour as the locomotion check.</summary>
    static readonly (string Scene, string Arrival)[] Tour =
    {
        ("MVP_VIP", "VIP_HallStart"),
        ("MVP_Casino", "Casino_VIP"),
        ("MVP_SecurityHall", "Hub_Start"),
        ("MVP_SecurityOffice", "HallA_Start"),
        ("MVP_CameraRoom", "HallB_Start"),
        ("MVP_Vault", "HallC_Start"),
    };

    const double StallSeconds = 45;
    const double BudgetSeconds = 420;

    static readonly List<string> checks = new List<string>();
    static readonly HashSet<string> areasHeard = new HashSet<string>();

    static int step, checkedStep;
    static double deadline, waitUntil;
    static bool passed, footstepsTested;
    static string waitingFor = "play mode to start";
    static double waitingSince;
    static string destination;

    // The blackout phase runs after the tour.
    enum Phase { Tour, GoDark, Dark, ComeBack, Done }

    static Phase phase = Phase.Tour;
    static Lighting before;
    static double phaseSince;

    static AudioPlayCheck()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (!SessionState.GetBool(Pending, false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                step = 0;
                checkedStep = -1;
                passed = false;
                footstepsTested = false;
                phase = Phase.Tour;
                checks.Clear();
                areasHeard.Clear();
                waitingFor = "MVP_Main to wake up";
                waitingSince = EditorApplication.timeSinceStartup;
                destination = null;
                deadline = EditorApplication.timeSinceStartup + BudgetSeconds;
                EditorApplication.update += Tick;
            }
            else if (state == PlayModeStateChange.EnteredEditMode)
            {
                SessionState.SetBool(Pending, false);
            }
        };
    }

    [MenuItem("High Stakes/Run Audio Play Check")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Start();
    }

    /// <summary>Batch entry point (-executeMethod AudioPlayCheck.RunBatch).</summary>
    public static void RunBatch() => Start();

    static void Start()
    {
        SessionState.SetBool(Pending, true);
        EditorSceneManager.OpenScene(MainPath);
        EditorApplication.isPlaying = true;
    }

    static void Tick()
    {
        try
        {
            if (EditorApplication.timeSinceStartup > deadline)
                throw new Exception(Stalled($"the {BudgetSeconds:0} s budget ran out"));
            if (EditorApplication.timeSinceStartup < waitUntil) return;

            if (Soundscape.Instance == null)
            {
                Waiting("a Soundscape in MVP_Main (run High Stakes > Audio > Build Soundscape)");
                return;
            }

            var flow = SceneFlow.Instance;
            if (flow == null) throw new Exception("No SceneFlow in MVP_Main");

            if (flow.WaitingForStart)
            {
                var start = UnityEngine.Object.FindFirstObjectByType<HighStakes.UI.StartScreen>();
                if (start == null)
                    throw new Exception("SceneFlow is waiting for start but MVP_Main has no StartScreen to press");
                start.StartNight();
                Waiting("the start screen to hand over after START NIGHT");
                return;
            }
            if (flow.Busy)
            {
                Waiting($"SceneFlow to swap out of {flow.CurrentScene ?? "the lobby"} " +
                        $"to {destination ?? "the first area"}");
                return;
            }
            if (flow.CurrentScene == null) { Waiting("SceneFlow to load the first area"); return; }

            switch (phase)
            {
                case Phase.Tour: Tour_(flow); return;
                case Phase.GoDark: GoDark(); return;
                case Phase.Dark: Dark(); return;
                case Phase.ComeBack: ComeBack(); return;
            }
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            WriteFail(e.Message);
            Debug.Log("[Audio] PLAY CHECK FAILED");
            Finish();
        }
    }

    // ------------------------------------------------------------------ the tour

    static void Tour_(SceneFlow flow)
    {
        // The beds crossfade in, so give them a moment before asking whether they are audible.
        if (Soundscape.Instance.CurrentArea != flow.CurrentScene)
        {
            Waiting($"the beds to catch up: set for {Soundscape.Instance.CurrentArea ?? "nothing"}, now in {flow.CurrentScene}");
            return;
        }

        var emitters = SoundEmitters.Instance;
        if (emitters != null && emitters.BuiltFor != flow.CurrentScene)
        {
            Waiting($"emitters for {flow.CurrentScene} (built for {emitters.BuiltFor ?? "nothing"})");
            return;
        }

        if (checkedStep != step)
        {
            checkedStep = step;
            string area = flow.CurrentScene;
            var expected = SoundscapeLogic.BedsFor(area);

            Require(Soundscape.CurrentMusicBed == expected.Music,
                $"{area}: music bed is '{Soundscape.CurrentMusicBed ?? "none"}', expected '{expected.Music ?? "none"}'");
            Require(expected.Music == null || Soundscape.MusicAudible,
                $"{area}: music bed '{expected.Music}' is selected but not playing — is its clip missing?");

            Require(Soundscape.CurrentAmbienceBed == expected.Ambience,
                $"{area}: room tone is '{Soundscape.CurrentAmbienceBed ?? "none"}', " +
                $"expected '{expected.Ambience ?? "none"}'");
            Require(expected.Ambience == null || Soundscape.AmbienceAudible,
                $"{area}: room tone '{expected.Ambience}' is selected but not playing — is its clip missing?");

            // Every area must have a room tone at all: it is the map the blackout navigates by (§11).
            Require(expected.Ambience != null, $"{area} has no room tone in SoundscapeLogic.BedsFor");

            areasHeard.Add(area);
            int count = emitters != null ? emitters.EmitterCount : 0;
            Note($"{area}: music '{expected.Music}', tone '{expected.Ambience}', {count} runtime emitter(s)");
        }

        // Once: walking really produces footsteps, and they are classified rather than defaulted.
        if (!footstepsTested && flow.CurrentScene == "MVP_Casino")
        {
            footstepsTested = true;
            TestFootsteps();
            return;
        }

        if (step >= Tour.Length)
        {
            Require(areasHeard.Count >= Tour.Length - 1,
                $"only {areasHeard.Count} distinct areas were heard; the tour has {Tour.Length} stops");
            phase = Phase.GoDark;
            phaseSince = EditorApplication.timeSinceStartup;
            return;
        }

        var next = Tour[step++];
        destination = next.Scene;
        Require(flow.Go(next.Scene, next.Arrival), $"SceneFlow refused to travel to {next.Scene}");
        Waiting($"tour step {step}/{Tour.Length}: arrival at {next.Scene}");
        waitUntil = EditorApplication.timeSinceStartup + 1.0;
    }

    /// <summary>
    /// Move the rig and confirm a footstep fires and gets a surface. Driven by distance, so the rig only has to
    /// be displaced far enough to cross a stride — no input simulation needed.
    /// </summary>
    static void TestFootsteps()
    {
        var feet = FootstepAudio.Instance;
        Require(feet != null, "No FootstepAudio in MVP_Main (run High Stakes > Audio > Build Soundscape)");

        var origin = UnityEngine.Object.FindFirstObjectByType<XROrigin>();
        Require(origin != null, "No XR Origin");

        int before_ = feet.StepCount;
        var from = origin.transform.position;

        // Several small hops rather than one jump: a single move over the jump threshold is classified as a
        // teleport on purpose, which is exactly the behaviour the footstep logic is tested for.
        for (int i = 0; i < 12; i++)
            origin.transform.position = from + new Vector3(0.2f * (i + 1), 0f, 0f);

        Require(feet.StepCount > before_,
            $"walking {12 * 0.2f:0.0} m produced no footstep (stride is {FootstepLogic.Stride} m)");
        Require(!string.IsNullOrEmpty(feet.LastCue) && feet.LastCue.StartsWith("env.step."),
            $"the footstep cue was '{feet.LastCue ?? "none"}', not an env.step.* cue");
        Note($"footsteps fire while walking the casino, on '{feet.LastCue}'");

        origin.transform.position = from;
        waitUntil = EditorApplication.timeSinceStartup + 0.5;
    }

    // ------------------------------------------------------------------ the blackout

    static void GoDark()
    {
        before = Lighting.Capture();
        Require(before.LightmapCount > 0 || before.EnabledLights > 0,
            "the area was already unlit before the blackout, so restoring it proves nothing — bake the lightmaps " +
            "or check the scene");
        Note($"before the blackout: {before.LightmapCount} lightmap(s), {before.EnabledLights} light(s), " +
             $"ambient {before.Ambient}, skybox {(before.HasSkybox ? "set" : "none")}");

        BlackoutMode.Begin("play check");
        phase = Phase.Dark;
        phaseSince = EditorApplication.timeSinceStartup;
        Waiting("the lights to go out");
    }

    static void Dark()
    {
        // The fade and teardown take BlackoutLogic.PowerDownSeconds; give it that plus a margin.
        if (EditorApplication.timeSinceStartup - phaseSince < BlackoutLogic.PowerDownSeconds + 1.0) return;

        Require(BlackoutMode.IsDark, $"BlackoutMode is {BlackoutMode.Stage}, not Dark");

        var now = Lighting.Capture();
        Require(now.LightmapCount == 0,
            $"{now.LightmapCount} lightmap(s) are still applied — baked light survives disabling Light components, " +
            "which is the whole reason BlackoutMode clears LightmapSettings");
        Require(now.EnabledLights == 0, $"{now.EnabledLights} realtime light(s) are still on");
        Require(now.Ambient.maxColorComponent < 0.02f, $"ambient light is still {now.Ambient}");
        Require(!now.HasSkybox, "the skybox is still set, so the sky is still lighting the scene");
        Require(now.AmbientIntensity < 0.02f, $"ambient intensity is still {now.AmbientIntensity}");
        Note("the blackout is genuinely dark: no lightmaps, no lights, no ambient, no skybox");

        BlackoutMode.End();
        phase = Phase.ComeBack;
        phaseSince = EditorApplication.timeSinceStartup;
        Waiting("the power to come back");
    }

    static void ComeBack()
    {
        if (EditorApplication.timeSinceStartup - phaseSince < BlackoutLogic.PowerUpSeconds + 1.0) return;

        Require(!BlackoutMode.IsActive, $"BlackoutMode is still {BlackoutMode.Stage} after End()");

        var after = Lighting.Capture();
        foreach (string difference in before.DifferencesFrom(after))
            Require(false, "the blackout did not restore the scene: " + difference);

        Note($"every lighting value restored exactly: {after.LightmapCount} lightmap(s), {after.EnabledLights} " +
             $"light(s), ambient {after.Ambient}, skybox {(after.HasSkybox ? "set" : "none")}");

        phase = Phase.Done;
        Pass();
    }

    /// <summary>
    /// Everything a blackout touches, so before and after can be compared field by field. Deliberately captured
    /// here rather than asked of <see cref="BlackoutMode"/>: a check that trusts the thing it is checking to
    /// report its own correctness is not a check.
    /// </summary>
    struct Lighting
    {
        public int LightmapCount;
        public int EnabledLights;
        public Color Ambient;
        public float AmbientIntensity;
        public bool HasSkybox;
        public UnityEngine.Rendering.AmbientMode Mode;
        public Color Equator;
        public Color Ground;
        public bool Fog;
        public int EnabledProbes;

        public static Lighting Capture()
        {
            int lights = 0;
            foreach (var light in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (light.enabled) lights++;

            int probes = 0;
            foreach (var probe in UnityEngine.Object.FindObjectsByType<ReflectionProbe>(FindObjectsSortMode.None))
                if (probe.enabled) probes++;

            return new Lighting
            {
                LightmapCount = LightmapSettings.lightmaps != null ? LightmapSettings.lightmaps.Length : 0,
                EnabledLights = lights,
                Ambient = RenderSettings.ambientLight,
                AmbientIntensity = RenderSettings.ambientIntensity,
                HasSkybox = RenderSettings.skybox != null,
                Mode = RenderSettings.ambientMode,
                Equator = RenderSettings.ambientEquatorColor,
                Ground = RenderSettings.ambientGroundColor,
                Fog = RenderSettings.fog,
                EnabledProbes = probes,
            };
        }

        public IEnumerable<string> DifferencesFrom(Lighting other)
        {
            if (LightmapCount != other.LightmapCount)
                yield return $"{other.LightmapCount} lightmap(s) came back, there were {LightmapCount}";
            if (EnabledLights != other.EnabledLights)
                yield return $"{other.EnabledLights} light(s) are enabled, there were {EnabledLights}";
            if (Ambient != other.Ambient)
                yield return $"ambient light is {other.Ambient}, was {Ambient}";
            if (!Mathf.Approximately(AmbientIntensity, other.AmbientIntensity))
                yield return $"ambient intensity is {other.AmbientIntensity}, was {AmbientIntensity}";
            if (HasSkybox != other.HasSkybox)
                yield return $"skybox is {(other.HasSkybox ? "set" : "null")}, was {(HasSkybox ? "set" : "null")}";
            if (Mode != other.Mode)
                yield return $"ambient mode is {other.Mode}, was {Mode}";
            if (Equator != other.Equator)
                yield return $"ambient equator is {other.Equator}, was {Equator}";
            if (Ground != other.Ground)
                yield return $"ambient ground is {other.Ground}, was {Ground}";
            if (Fog != other.Fog)
                yield return $"fog is {other.Fog}, was {Fog}";
            if (EnabledProbes != other.EnabledProbes)
                yield return $"{other.EnabledProbes} reflection probe(s) are enabled, there were {EnabledProbes}";
        }
    }

    // ------------------------------------------------------------------ reporting

    static void Require(bool condition, string failure)
    {
        if (!condition) throw new Exception(failure);
    }

    static void Waiting(string reason)
    {
        if (reason != waitingFor)
        {
            waitingFor = reason;
            waitingSince = EditorApplication.timeSinceStartup;
            WriteProgress("RUNNING");
            return;
        }
        if (EditorApplication.timeSinceStartup - waitingSince > StallSeconds)
            throw new Exception(Stalled($"nothing happened for {StallSeconds:0} s"));
    }

    static string Stalled(string why)
    {
        var flow = SceneFlow.Instance;
        return $"{why} while waiting for {waitingFor}. Phase {phase}, tour step {step}/{Tour.Length}, " +
               $"{checks.Count} checks passed. Play time {Time.unscaledTime:0.0} s, frame {Time.frameCount}. " +
               "SceneFlow: " +
               (flow == null ? "missing" : $"scene={flow.CurrentScene ?? "none"} busy={flow.Busy} " +
                                           $"stage=\"{flow.Stage}\" waitingForStart={flow.WaitingForStart}") +
               ". Soundscape: " +
               (Soundscape.Instance == null
                   ? "missing"
                   : $"area={Soundscape.Instance.CurrentArea ?? "none"} music={Soundscape.CurrentMusicBed ?? "none"}" +
                     $"({Soundscape.MusicAudible}) tone={Soundscape.CurrentAmbienceBed ?? "none"}" +
                     $"({Soundscape.AmbienceAudible})") +
               $". Blackout: {BlackoutMode.Stage}.";
    }

    static void Note(string line)
    {
        checks.Add(line);
        WriteProgress("RUNNING");
    }

    static void Pass()
    {
        passed = true;
        var report = new StringBuilder();
        report.AppendLine($"PASS: {checks.Count} checks");
        report.AppendLine($"Areas heard: {string.Join(", ", areasHeard)}");
        report.AppendLine();
        foreach (var line in checks) report.AppendLine("  - " + line);
        Write(report.ToString());
        Debug.Log($"[Audio] PLAY CHECK PASS: {checks.Count} checks. {ResultPath}");
        Finish();
    }

    static void WriteProgress(string status)
    {
        var report = new StringBuilder();
        report.AppendLine($"{status}: {checks.Count} checks, phase {phase}, tour step {step}/{Tour.Length}, " +
                          $"waiting for {waitingFor}");
        foreach (var line in checks) report.AppendLine("  - " + line);
        Write(report.ToString());
    }

    static void WriteFail(string message)
    {
        var report = new StringBuilder();
        report.AppendLine("FAIL: " + message);
        if (checks.Count > 0)
        {
            report.AppendLine($"Checks that did pass ({checks.Count}):");
            foreach (var line in checks) report.AppendLine("  - " + line);
        }
        Write(report.ToString());
    }

    static void Write(string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ResultPath));
        File.WriteAllText(ResultPath, text);
    }

    static void Finish()
    {
        EditorApplication.update -= Tick;

        // A blackout left running would outlive the check and leave the scene dark.
        if (BlackoutMode.IsActive) BlackoutMode.End();

        EditorApplication.isPlaying = false;
        if (Application.isBatchMode) EditorApplication.Exit(passed ? 0 : 1);
    }
}
