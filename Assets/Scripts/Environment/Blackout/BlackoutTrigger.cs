using HighStakes.Environment.Audio;
using HighStakes.Security;
using UnityEngine;

namespace HighStakes.Environment.Blackout
{
    /// <summary>
    /// Starts the blackout, and owns the breaker-throw cue that Slot B's wire panel hands to it.
    /// <para>
    /// <b>It touches nothing of Slot B's.</b> Ashton's <c>WirePanelPuzzle</c> already announces itself publicly:
    /// on solve it calls <c>CctvOutage.Cut(scene)</c>, which raises the static <see cref="CctvOutage.WentDown"/>
    /// event, and it leaves the <c>sec.breaker.throw</c> cue to us whenever this component is active (it checks
    /// <c>isActiveAndEnabled</c>, not <see cref="cutPowerOnBreakerThrown"/>) — so we play that cue on every feed
    /// cut whether or not we go on to cut the lights. Dropping it would leave his solve silent.
    /// </para>
    /// <para>
    /// <b>Why the lights no longer go out when the wire panel is solved.</b> This component used to treat
    /// <see cref="CctvOutage.WentDown"/> as "the player threw the main breaker" and black out the whole world
    /// 1.1 s after the panel was solved. That was my mistake, and it conflated two different things: the wire
    /// panel <i>reroutes a camera feed</i>, it does not cut the building's power. In play it read as the game
    /// breaking — you finish the puzzle and are instantly blind, with the note you just earned sitting in a
    /// cabinet you can no longer see. So <see cref="cutPowerOnBreakerThrown"/> is <b>off</b>: solving the panel
    /// takes the vault camera down, opens the cabinet and gives you the note, and the lights stay on.
    /// The blackout is still fully built — start it explicitly through <see cref="Fire"/> (the BLACKOUT RUN row)
    /// or by turning this back on for a scripted story beat that genuinely is a power cut.
    /// </para>
    /// Lives on MVP_Main so it hears the breaker whichever area the player is in.
    /// </summary>
    public class BlackoutTrigger : MonoBehaviour
    {
        [Tooltip("Cut ALL the lights when the breaker takes a camera feed down. Off by default: the wire panel " +
                 "reroutes a camera feed, it does not cut the building's power, and blacking the world out the " +
                 "instant that puzzle is solved reads as the game breaking. Start the blackout via Fire() instead.")]
        [SerializeField] private bool cutPowerOnBreakerThrown = false;

        [Tooltip("Master switch. Off holds the whole feature back — e.g. for a test round measuring something else.")]
        [SerializeField] private bool allowed = true;

        [Tooltip("Seconds between the breaker being thrown and the lights dying. A beat of nothing happening, so " +
                 "the player connects the two.")]
        [SerializeField, Min(0f)] private float delaySeconds = 1.1f;

        [Tooltip("How long the power stays out in the story beat (s), then the backup generator brings it back. " +
                 "0 = until something else calls BlackoutMode.End (nothing does yet, so the session would stay dark).")]
        [SerializeField, Min(0f)] private float holdSeconds = 60f;

        float fireAt = -1f;
        float endAt = -1f;

        void OnEnable()
        {
            // Always subscribed, even with the power cut switched off: WirePanelPuzzle hands us the breaker cue
            // whenever this component is active, so this handler is the only thing that will play it.
            CctvOutage.WentDown += OnFeedCut;
        }

        void OnDisable()
        {
            CctvOutage.WentDown -= OnFeedCut;
        }

        void OnFeedCut(string sceneName)
        {
            if (BlackoutMode.IsActive) return;

            // WirePanelPuzzle leaves this sound to us when we're installed. The player is standing at the panel when
            // they solve it, so play it where they are rather than at this object (MVP_Main's origin, out of earshot).
            var head = Camera.main;
            if (head != null) Soundscape.PlayAt("sec.breaker.throw", head.transform.position + head.transform.forward * 0.5f);
            else Soundscape.Play("sec.breaker.throw");

            // The feed going down is not a power cut. Unless this is deliberately armed as a story beat, the cue is
            // all that happens here — the player keeps their lights and goes to read the note.
            if (!allowed || !cutPowerOnBreakerThrown) return;

            fireAt = Time.unscaledTime + delaySeconds;
            Debug.Log($"[Blackout] Breaker thrown (feed '{sceneName}' down) — lights out in {delaySeconds:0.0}s.");
        }

        void Update()
        {
            float now = Time.unscaledTime;

            if (fireAt >= 0f && now >= fireAt)
            {
                fireAt = -1f;
                var head = Camera.main;
                if (head != null) Soundscape.PlayAt("dark.power.down", head.transform.position + Vector3.up * 2f);
                BlackoutMode.Begin("breaker");
                endAt = holdSeconds > 0f ? now + holdSeconds + BlackoutLogic.PowerDownSeconds : -1f;
            }

            if (endAt >= 0f && now >= endAt)
            {
                endAt = -1f;
                var head = Camera.main;
                if (head != null) Soundscape.PlayAt("dark.power.up", head.transform.position + Vector3.up * 2f);
                BlackoutMode.End();
            }
        }

        /// <summary>Cut the power from anywhere (a test, a menu row, a future story beat).</summary>
        public void Fire(string reason)
        {
            if (!allowed) return;
            BlackoutMode.Begin(reason);
        }
    }
}
