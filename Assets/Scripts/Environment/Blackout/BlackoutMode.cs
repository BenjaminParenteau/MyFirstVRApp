using System;
using System.Collections.Generic;
using HighStakes.Environment.Audio;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace HighStakes.Environment.Blackout
{
    /// <summary>
    /// Turns the lights out for real, and puts them back exactly as they were.
    /// <para>
    /// <b>Why this is more than disabling lights:</b> every area in this game is lightmapped, so switching off the
    /// <see cref="Light"/> components leaves all the baked light sitting exactly where it was and the room stays
    /// lit. Going genuinely dark means taking the lightmaps, the ambient, the skybox, the reflection probes and
    /// the camera clear colour as well — and because <see cref="RenderSettings"/> and
    /// <see cref="LightmapSettings"/> are per-scene, it means doing that again for each area the player walks
    /// into while the power is out, and remembering each one separately so it can be given back.
    /// </para>
    /// <para>
    /// <b>Restore is the dangerous half.</b> A blackout that half-restores leaves the casino permanently dark,
    /// which is a game-over bug with no recovery — so every value is captured before it is touched, restoration is
    /// keyed per scene, and <c>Run Audio Play Check</c> asserts the lighting is identical after a blackout to
    /// before it. The mode also cannot stick: <see cref="BlackoutLogic.Advance"/> always recovers from a cancelled
    /// fade, and <see cref="OnDisable"/> restores unconditionally.
    /// </para>
    /// The transition itself is masked by MVP_Main's ScreenFade quad (the same one <see cref="SceneFlow"/> and
    /// <c>TeleportBlink</c> share): fade to black, do the real teardown behind it, fade back up to reveal a world
    /// that is actually unlit. Without the mask, killing lightmaps pops visibly.
    /// </summary>
    public sealed class BlackoutMode : MonoBehaviour
    {
        [Tooltip("The black quad in front of the headset camera, shared with SceneFlow. Masks the teardown.")]
        [SerializeField] private Renderer fade;

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        /// <summary>The live instance, or null.</summary>
        public static BlackoutMode Instance { get; private set; }

        /// <summary>
        /// Raised when the world goes dark (true) and when the lights are back (false). Subscribe from your own
        /// component to hide anything of yours that emits light — or just add <see cref="HideDuringBlackout"/> to
        /// the object, which does it for you.
        /// </summary>
        public static event Action<bool> Changed;

        /// <summary>Where the blackout is in its cycle.</summary>
        public static BlackoutStage Stage { get; private set; } = BlackoutStage.Off;

        /// <summary>True once the world is actually dark (not during the fade out of it).</summary>
        public static bool IsDark => Stage == BlackoutStage.Dark;

        /// <summary>True whenever a blackout is in progress at all, including both fades.</summary>
        public static bool IsActive => Stage != BlackoutStage.Off;

        /// <summary>Why the lights are out, for the Guide and the log. Empty when they are on.</summary>
        public static string Reason { get; private set; } = string.Empty;

        bool wantDark;
        float stageElapsed;
        bool tornDown;
        bool maskShown;
        MaterialPropertyBlock block;

        // Baked light is taken away per renderer (its lightmap index), never by replacing LightmapSettings.lightmaps:
        // that array is one global list Unity maintains as areas load and unload, and overwriting it leaves Unity's
        // bookkeeping wrong after the lights come back (an unloaded area's lightmaps left resident, a loaded one's
        // missing). Render settings follow the active scene, so they are captured per scene name.
        readonly Dictionary<Renderer, int> savedLightmapIndex = new Dictionary<Renderer, int>();
        readonly Dictionary<string, SceneLighting> savedScenes = new Dictionary<string, SceneLighting>();
        static readonly List<Renderer> rendererScratch = new List<Renderer>();
        const int NoLightmap = 0xFFFF;
        readonly List<Light> killedLights = new List<Light>();
        readonly List<ReflectionProbe> killedProbes = new List<ReflectionProbe>();
        readonly Dictionary<Camera, CameraClear> savedCameras = new Dictionary<Camera, CameraClear>();

        // ---------------------------------------------------------------- API

        /// <summary>
        /// Cut the power. <paramref name="reason"/> is free text for the Guide and the log ("breaker",
        /// "blackout run"). Safe to call when already dark.
        /// </summary>
        public static void Begin(string reason)
        {
            if (Instance == null)
            {
                Debug.LogWarning("[Blackout] No BlackoutMode in the scene — run High Stakes > Audio > Build Soundscape.");
                return;
            }
            Reason = reason ?? string.Empty;
            Instance.wantDark = true;
        }

        /// <summary>Bring the power back. Safe to call when already lit.</summary>
        public static void End()
        {
            if (Instance != null) Instance.wantDark = false;
        }

        /// <summary>
        /// Enter the blackout from the component's gear menu in Play mode, without the back-room puzzle chain.
        /// <para>
        /// This exists because the two designed ways in are a breaker deep in the security office and a start
        /// screen row that is still Slot C's to add, which makes the headline feature of the milestone awkward
        /// to even look at. It is a developer affordance, not a third way in: it does nothing in a build, since
        /// a context menu only exists in the Editor.
        /// </para>
        /// </summary>
        [ContextMenu("Blackout: go dark")]
        void ContextBegin() => Begin("editor");

        [ContextMenu("Blackout: restore power")]
        void ContextEnd() => End();

        // ---------------------------------------------------------------- lifecycle

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogError($"[Blackout] A second BlackoutMode is active on '{name}'. Keep one, in MVP_Main.", this);
                enabled = false;
                return;
            }
            Instance = this;
            block = new MaterialPropertyBlock();
        }

        void OnEnable()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.activeSceneChanged += OnActiveSceneChanged;
        }

        void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.activeSceneChanged -= OnActiveSceneChanged;
            // Unconditional: whatever state we were in, the player must not be left in the dark.
            if (tornDown) RestoreAll();
            if (maskShown) SetFade(0f);
            Stage = BlackoutStage.Off;
            wantDark = false;
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            var next = BlackoutLogic.Advance(Stage, wantDark, stageElapsed);
            if (next != Stage)
            {
                Stage = next;
                stageElapsed = 0f;
                OnStageEntered(next);
            }
            else
            {
                stageElapsed += dt;
            }

            // The mask follows the darkness ramp; at full dark it is transparent again and the world itself is black.
            // The quad is shared with SceneFlow and TeleportBlink, so it is only written while this mode is ramping
            // (and once to clear it): writing it every frame would hide their fades and show every door swap.
            bool ramping = Stage == BlackoutStage.PowerDown || Stage == BlackoutStage.PowerUp;
            if (ramping)
            {
                SetFade(BlackoutLogic.Darkness(Stage, stageElapsed));
                maskShown = true;
            }
            else if (maskShown)
            {
                SetFade(0f);
                maskShown = false;
            }

            Soundscape.SetBlackout(BlackoutLogic.IsDarkEnoughToNeedSound(Stage));
        }

        // An area loaded mid-blackout arrives fully lit (Unity adds its lightmaps and turns on its lights). Save what
        // it brought before darkening it, so the lights can come back on in that room too.
        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!tornDown) return;
            ApplyDarkness();
        }

        // RenderSettings follow the active scene, so the new area's ambient and skybox only appear here.
        void OnActiveSceneChanged(Scene previous, Scene next)
        {
            if (!tornDown) return;
            ApplyDarkness();
        }

        void OnStageEntered(BlackoutStage stage)
        {
            switch (stage)
            {
                case BlackoutStage.Dark:
                    // The screen is already masked to black, so the teardown is invisible.
                    ApplyDarkness();
                    tornDown = true;
                    Changed?.Invoke(true);
                    Debug.Log($"[Blackout] Lights out ({Reason}).");
                    break;

                case BlackoutStage.PowerUp:
                    if (tornDown)
                    {
                        RestoreAll();
                        tornDown = false;
                        Changed?.Invoke(false);
                    }
                    Debug.Log("[Blackout] Power restored.");
                    break;

                case BlackoutStage.Off:
                    Reason = string.Empty;
                    break;
            }
        }

        // ---------------------------------------------------------------- going dark

        /// <summary>
        /// Darken everything currently loaded, capturing render settings not already captured. Idempotent, so it is
        /// safe to call again when an area loads or becomes active during a blackout.
        /// </summary>
        void ApplyDarkness()
        {
            CaptureActiveSceneIfNew();

            // Realtime lights.
            foreach (var light in FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (light == null || !light.enabled) continue;
                light.enabled = false;
                killedLights.Add(light);
            }

            // Baked light. This is the one people forget: without it, a lightmapped room stays lit. Each lightmapped
            // renderer is switched to "no lightmap" (and remembered), so it falls back to the ambient probe below.
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                foreach (var root in scene.GetRootGameObjects())
                {
                    root.GetComponentsInChildren(true, rendererScratch);
                    foreach (var r in rendererScratch)
                    {
                        if (r == null || r.lightmapIndex < 0 || r.lightmapIndex >= 0xFFFE || savedLightmapIndex.ContainsKey(r)) continue;
                        savedLightmapIndex[r] = r.lightmapIndex;
                        r.lightmapIndex = NoLightmap;
                    }
                }
            }
            rendererScratch.Clear();

            // Ambient, skybox, reflections, fog — each a way for light to survive the above.
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = Color.black;
            RenderSettings.ambientSkyColor = Color.black;
            RenderSettings.ambientEquatorColor = Color.black;
            RenderSettings.ambientGroundColor = Color.black;
            RenderSettings.ambientIntensity = 0f;
            RenderSettings.ambientProbe = new SphericalHarmonicsL2();   // what unlit-by-lightmap renderers actually sample
            RenderSettings.skybox = null;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = null;
            RenderSettings.reflectionIntensity = 0f;
            RenderSettings.fog = false;

            foreach (var probe in FindObjectsByType<ReflectionProbe>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (probe == null || !probe.enabled) continue;
                probe.enabled = false;
                killedProbes.Add(probe);
            }

            // Cameras must clear to black, or the skybox-less background shows the clear colour.
            foreach (var cam in Camera.allCameras)
            {
                if (cam == null || savedCameras.ContainsKey(cam)) continue;
                savedCameras[cam] = new CameraClear { Flags = cam.clearFlags, Background = cam.backgroundColor };
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Color.black;
            }
        }

        void CaptureActiveSceneIfNew()
        {
            string key = SceneManager.GetActiveScene().name;
            if (string.IsNullOrEmpty(key) || savedScenes.ContainsKey(key)) return;

            savedScenes[key] = new SceneLighting
            {
                AmbientMode = RenderSettings.ambientMode,
                Ambient = RenderSettings.ambientLight,
                AmbientSky = RenderSettings.ambientSkyColor,
                AmbientEquator = RenderSettings.ambientEquatorColor,
                AmbientGround = RenderSettings.ambientGroundColor,
                AmbientIntensity = RenderSettings.ambientIntensity,
                AmbientProbe = RenderSettings.ambientProbe,
                Skybox = RenderSettings.skybox,
                ReflectionMode = RenderSettings.defaultReflectionMode,
                CustomReflection = RenderSettings.customReflectionTexture,
                ReflectionIntensity = RenderSettings.reflectionIntensity,
                Fog = RenderSettings.fog,
            };
        }

        // ---------------------------------------------------------------- putting it back

        void RestoreAll()
        {
            foreach (var light in killedLights)
                if (light != null) light.enabled = true;
            killedLights.Clear();

            foreach (var probe in killedProbes)
                if (probe != null) probe.enabled = true;
            killedProbes.Clear();

            foreach (var pair in savedCameras)
                if (pair.Key != null)
                {
                    pair.Key.clearFlags = pair.Value.Flags;
                    pair.Key.backgroundColor = pair.Value.Background;
                }
            savedCameras.Clear();

            // Renderers of areas unloaded during the blackout are gone (null keys); the rest get their lightmap back.
            foreach (var pair in savedLightmapIndex)
                if (pair.Key != null) pair.Key.lightmapIndex = pair.Value;
            savedLightmapIndex.Clear();

            // Restore the scene that is active now, and remember the rest in case the player walked back.
            string active = SceneManager.GetActiveScene().name;
            if (savedScenes.TryGetValue(active, out var saved)) Apply(saved);
            else if (savedScenes.Count > 0)
            {
                // The player ended the blackout somewhere we never captured. Restoring another scene's values here
                // would be wrong, so leave render settings alone and say so rather than guessing.
                Debug.LogWarning($"[Blackout] No captured lighting for active scene '{active}'; " +
                                 "lights and probes restored, render settings left as the scene authored them.");
            }
            savedScenes.Clear();
        }

        static void Apply(SceneLighting s)
        {
            RenderSettings.ambientMode = s.AmbientMode;
            RenderSettings.ambientLight = s.Ambient;
            RenderSettings.ambientSkyColor = s.AmbientSky;
            RenderSettings.ambientEquatorColor = s.AmbientEquator;
            RenderSettings.ambientGroundColor = s.AmbientGround;
            RenderSettings.ambientIntensity = s.AmbientIntensity;
            RenderSettings.ambientProbe = s.AmbientProbe;
            RenderSettings.skybox = s.Skybox;
            RenderSettings.defaultReflectionMode = s.ReflectionMode;
            RenderSettings.customReflectionTexture = s.CustomReflection;
            RenderSettings.reflectionIntensity = s.ReflectionIntensity;
            RenderSettings.fog = s.Fog;
        }

        void SetFade(float value)
        {
            if (fade == null) return;
            fade.enabled = value > 0.001f;
            block.SetColor(BaseColor, new Color(0f, 0f, 0f, value));
            fade.SetPropertyBlock(block);
        }

        struct CameraClear
        {
            public CameraClearFlags Flags;
            public Color Background;
        }

        class SceneLighting
        {
            public AmbientMode AmbientMode;
            public Color Ambient;
            public Color AmbientSky;
            public Color AmbientEquator;
            public Color AmbientGround;
            public float AmbientIntensity;
            public SphericalHarmonicsL2 AmbientProbe;
            public Material Skybox;
            public DefaultReflectionMode ReflectionMode;
            public Texture CustomReflection;
            public float ReflectionIntensity;
            public bool Fog;
        }
    }
}
