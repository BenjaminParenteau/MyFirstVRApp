using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;

namespace HighStakes.Environment.Audio
{
    /// <summary>
    /// Gives the player footsteps, chosen by what they are standing on.
    /// <para>
    /// Lives on MVP_Main's Soundscape object (added by <c>AudioBuilder</c>) and finds the one XR Origin at
    /// runtime, exactly as <see cref="TeleportSurfaces"/> does — nothing is attached inside the rig prefab, so a
    /// slice scene played on its own with a <see cref="SoloTestRoot"/> rig gets footsteps for free and the one
    /// shared rig stays untouched (StyleGuide §5c).
    /// </para>
    /// Paced by distance through <see cref="FootstepLogic"/> and classified by name through
    /// <see cref="SurfaceLogic"/>, so both halves are testable without a headset. <b>Footsteps are the spine of
    /// blackout navigation</b>: they are how a player with no picture knows they are moving, how fast, and what
    /// they are crossing. They are deliberately not suppressed in the dark.
    /// </summary>
    public sealed class FootstepAudio : MonoBehaviour
    {
        [Header("Pacing")]
        [Tooltip("Metres between footsteps. 0.7 is about an adult stride.")]
        [SerializeField] float stride = FootstepLogic.Stride;

        [Tooltip("Scales every footstep, on top of the cue's own volume and the Sfx bus.")]
        [Range(0f, 2f)]
        [SerializeField] float volume = 1f;

        [Header("Surface detection")]
        [Tooltip("How far above the rig's feet to start the downward ray (m).")]
        [SerializeField] float rayUp = 0.4f;
        [Tooltip("How far below the rig's feet to look for a floor (m).")]
        [SerializeField] float rayDown = 1.2f;

        public static FootstepAudio Instance { get; private set; }

        /// <summary>Steps played since this component woke. Read by the play check.</summary>
        public int StepCount { get; private set; }

        /// <summary>The cue the last step used, or null before the first step. For the play check and the Inspector.</summary>
        public string LastCue { get; private set; }

        // Classifying a surface means a GetComponent and a string compare, so the answer is remembered per
        // collider: the player takes hundreds of steps on the same casino floor, and only the first should pay
        // for working out that it is carpet.
        readonly Dictionary<Collider, string> cueByCollider = new Dictionary<Collider, string>();
        readonly RaycastHit[] hits = new RaycastHit[8];

        /// <summary>Seconds between attempts to find the <see cref="MoveRamp"/> when there isn't one.</summary>
        const float RampSearchInterval = 2f;

        XROrigin origin;
        MoveRamp ramp;
        float nextRampSearch;
        Vector3 lastPosition;
        Vector3 lastDirection = Vector3.forward;
        float accumulated;
        float speed;
        int layers;
        bool tracking;

        void Awake()
        {
            Instance = this;
            layers = TeleportClearance.BlockingLayers();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            if (!Find()) return;

            var now = origin.transform.position;

            // A swap unloads the floor under the player and then moves the rig; neither is walking.
            var flow = SceneFlow.Instance;
            if (flow != null && (flow.Busy || flow.WaitingForStart))
            {
                Rearm(now);
                return;
            }

            if (!tracking)
            {
                Rearm(now);
                return;
            }

            var delta = now - lastPosition;
            delta.y = 0f;                                   // a lift or a stair is not extra stride
            float distance = delta.magnitude;
            lastPosition = now;

            // A teleport, a door or a fast travel: one arrival cue, not a burst of steps. Land() handles the
            // teleport case; a door swap is already covered by the door's own cue.
            if (FootstepLogic.IsJump(distance))
            {
                accumulated = 0f;
                speed = 0f;
                return;
            }

            float dt = Time.deltaTime;
            speed = dt > 0f ? distance / dt : 0f;
            if (distance >= FootstepLogic.MinMovement) lastDirection = delta / distance;

            bool moving = distance >= FootstepLogic.MinMovement;
            if (FootstepLogic.Advance(ref accumulated, distance, moving, stride))
                Step(now);
        }

        void Rearm(Vector3 at)
        {
            lastPosition = at;
            accumulated = 0f;
            speed = 0f;
            tracking = true;
        }

        bool Find()
        {
            if (origin == null)
            {
                origin = FindFirstObjectByType<XROrigin>();
                if (origin == null) return false;
                Rearm(origin.transform.position);
            }
            return true;
        }

        /// <summary>
        /// One soft step on arrival, for a teleport. Called by <see cref="TeleportBlink"/> so the landing has
        /// weight instead of the player simply being somewhere else, and it resets the stride so the next real
        /// step is a full one rather than landing immediately.
        /// </summary>
        public void Land()
        {
            if (!Find()) return;
            accumulated = 0f;
            lastPosition = origin.transform.position;
            Soundscape.PlayAt("env.teleport.arrive", origin.transform.position, volume);
            StepCount++;
            LastCue = "env.teleport.arrive";
        }

        /// <summary>Safe to call with no instance loaded, like the rest of the audio API.</summary>
        public static void Landed() => Instance?.Land();

        void Step(Vector3 feet)
        {
            string cue = CueUnder(feet);
            if (cue == null) return;                        // nothing underneath: mid-air, or an unlit scene edge

            // Alternate left and right of the direction of travel. In headphones this is most of what stops
            // footsteps reading as a metronome, and it costs one cross product.
            var right = Vector3.Cross(Vector3.up, lastDirection);
            var at = feet + right * FootstepLogic.FootOffset(StepCount);

            Soundscape.PlayAt(cue, at, volume * FootstepLogic.StepVolume(speed, TopSpeed()));
            StepCount++;
            LastCue = cue;
        }

        /// <summary>
        /// The rig's full speed, for scaling step volume. Cached: this is on the per-step path, and a scene-wide
        /// search a couple of times a second is exactly the kind of cost that only shows up on device.
        /// <para>
        /// The miss has to be throttled, not just the hit. A scene with no <see cref="MoveRamp"/> at all — which
        /// is every slice scene played on its own — otherwise searched the whole scene on *every* step forever,
        /// because the cache only ever filled on success. It still retries rather than giving up permanently, so
        /// the rig arriving with a later scene load is picked up.
        /// </para>
        /// </summary>
        float TopSpeed()
        {
            if (ramp == null && Time.unscaledTime >= nextRampSearch)
            {
                ramp = FindFirstObjectByType<MoveRamp>();
                nextRampSearch = Time.unscaledTime + RampSearchInterval;
            }
            return ramp != null ? ramp.TopSpeed : 0f;
        }

        /// <summary>
        /// What is under the player's feet, as a cue id. Returns null when there is no floor at all, so a step
        /// is skipped rather than guessed.
        /// </summary>
        string CueUnder(Vector3 feet)
        {
            int count = Physics.RaycastNonAlloc(feet + Vector3.up * rayUp, Vector3.down, hits,
                rayUp + rayDown, layers, QueryTriggerInteraction.Ignore);

            Collider best = null;
            float bestY = float.NegativeInfinity;
            var rig = origin.transform;
            for (int i = 0; i < count; i++)
            {
                if (hits[i].normal.y < 0.5f) continue;                      // a wall face, not a floor
                if (hits[i].transform.IsChildOf(rig)) continue;             // the player's own body
                if (hits[i].point.y <= bestY) continue;
                bestY = hits[i].point.y;
                best = hits[i].collider;
            }
            if (best == null) return null;

            if (cueByCollider.TryGetValue(best, out string known)) return known;

            string cue = SurfaceLogic.FootstepCue(SurfaceLogic.KindOf(NameOf(best)));
            if (cueByCollider.Count > 512) cueByCollider.Clear();           // six areas of geometry, not a leak
            cueByCollider[best] = cue;
            return cue;
        }

        /// <summary>
        /// The material name and the object name together, which is what <see cref="SurfaceLogic"/> matches on.
        /// <c>sharedMaterial</c> on purpose: <c>material</c> would clone the material on first touch, which on a
        /// lightmapped static mesh breaks batching and leaks a material per floor the player walks on.
        /// </summary>
        static string NameOf(Collider collider)
        {
            string name = collider.name;
            var renderer = collider.GetComponent<Renderer>();
            if (renderer == null) renderer = collider.GetComponentInParent<Renderer>();
            if (renderer != null && renderer.sharedMaterial != null)
                name = renderer.sharedMaterial.name + " " + name;
            return name;
        }
    }
}
