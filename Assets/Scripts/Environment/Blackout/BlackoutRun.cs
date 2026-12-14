using System.Collections;
using System.Collections.Generic;
using HighStakes.Core;
using HighStakes.Environment.Audio;
using Unity.XR.CoreUtils;
using UnityEngine;

namespace HighStakes.Environment.Blackout
{
    /// <summary>
    /// The scored, replayable blackout challenge: the lights go out, three points in the room have to be found
    /// by ear, and the run is timed and ranked.
    /// <para>
    /// This is deliberately **not** the story blackout. Pulling the breaker in the security office is handled by
    /// <see cref="BlackoutTrigger"/> and is unscored — a story beat should not put a timer on the player. This is
    /// the mode as a *thing you can replay*, which is what a tester or a grader needs to be able to do fifteen
    /// seconds after putting the headset on.
    /// </para>
    /// <b>The course is generated, not authored.</b> It samples the floor
    /// <see cref="TeleportSurfaces"/> already mapped as walkable and picks points that are far apart and
    /// reachable, so a run works in every area with no content from anyone, cannot place an objective inside a
    /// wall, and puts no objects in any scene file (StyleGuide §11, rule 1). The rules themselves are in
    /// <see cref="BlackoutRunLogic"/> and tested without Unity.
    /// </summary>
    public sealed class BlackoutRun : MonoBehaviour
    {
        [Header("Course")]
        [Tooltip("How many points the player has to find.")]
        [SerializeField] int objectives = 3;

        [Tooltip("Seconds for the whole run. 0 = untimed.")]
        [SerializeField] float timeLimit = BlackoutRunLogic.TimeLimit;

        [Tooltip("Closest and furthest a generated objective may be from where the player is standing (m).")]
        [SerializeField] float minRange = 6f;
        [SerializeField] float maxRange = 26f;

        public static BlackoutRun Instance { get; private set; }

        /// <summary>How the current run is going. <see cref="RunState.Idle"/> when there isn't one.</summary>
        public RunState State { get; private set; } = RunState.Idle;

        /// <summary>Seconds since the lights went out on this run.</summary>
        public float Elapsed { get; private set; }

        /// <summary>Objectives reached so far.</summary>
        public int Reached { get; private set; }

        /// <summary>Objectives this run started with.</summary>
        public int Total { get; private set; }

        /// <summary>Score of the last finished run, or 0.</summary>
        public int LastScore { get; private set; }

        /// <summary>One line describing the last finished run. Empty before the first one.</summary>
        public string LastSummary { get; private set; } = string.Empty;

        readonly List<AudioBeacon> beacons = new List<AudioBeacon>();
        readonly List<Vector3> points = new List<Vector3>();
        readonly HashSet<string> saidOnce = new HashSet<string>();

        Transform root;
        XROrigin origin;
        IGuideVoice guide;
        float sinceProgress;
        int nudges;
        bool taughtPing;
        bool saidClose;

        void Awake() => Instance = this;

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void OnDisable() => Teardown();

        // ---------------------------------------------------------------- API

        /// <summary>
        /// Start a scored run where the player is standing. Safe to call with no instance loaded, so the start
        /// screen can wire a BLACKOUT RUN row to it without a null check.
        /// </summary>
        public static void StartRun()
        {
            if (Instance == null)
            {
                Debug.LogWarning("[BlackoutRun] No BlackoutRun loaded — run High Stakes > Audio > Build Soundscape.");
                return;
            }
            Instance.Begin();
        }

        /// <summary>Abandon a run and bring the lights back. Safe with no instance.</summary>
        public static void AbortRun() => Instance?.Abort();

        /// <summary>Start a run, replacing one already in progress.</summary>
        public void Begin()
        {
            if (!isActiveAndEnabled) return;
            Teardown();
            StartCoroutine(Run());
        }

        /// <summary>Abandon the run: lights back, beacons gone, nothing scored.</summary>
        public void Abort()
        {
            if (State == RunState.Running) State = RunState.Idle;
            Teardown();
            BlackoutMode.End();
        }

        // ---------------------------------------------------------------- the run

        IEnumerator Run()
        {
            if (!Find())
            {
                Debug.LogWarning("[BlackoutRun] No XR Origin in the scene; cannot start a run.");
                yield break;
            }

            // The floor map is what makes a generated objective reachable, and it rebuilds on every area
            // change, so wait for it rather than racing it.
            var surfaces = TeleportSurfaces.Instance;
            if (surfaces != null)
            {
                float waitUntil = Time.time + 5f;
                while (surfaces.Mapping && Time.time < waitUntil) yield return null;
            }

            if (!BuildCourse())
            {
                Debug.LogWarning("[BlackoutRun] Found no reachable floor far enough from the player to make a "
                                 + "course here. Stand somewhere more open, or check that teleport surfaces built.");
                yield break;
            }

            SonarPing.ResetCount();
            BlackoutProximity.ResetCount();
            Elapsed = 0f;
            sinceProgress = 0f;
            nudges = 0;
            Reached = 0;
            taughtPing = false;
            saidClose = false;
            saidOnce.Clear();
            Total = points.Count;
            State = RunState.Running;

            BlackoutMode.Begin("blackout run");
            Say(BlackoutRunLogic.LineStart);
        }

        void Update()
        {
            if (State != RunState.Running) return;
            if (!Find()) return;

            Elapsed += Time.deltaTime;
            sinceProgress += Time.deltaTime;

            if (!taughtPing && Elapsed >= BlackoutRunLogic.TeachPingAfterSeconds)
            {
                taughtPing = true;
                Say(BlackoutRunLogic.LineTeachPing);
            }

            float distance = DistanceToObjective();

            if (!saidClose && BlackoutRunLogic.IsClose(distance))
            {
                saidClose = true;
                Say(BlackoutRunLogic.LineClose);
            }

            if (BlackoutRunLogic.HasArrived(distance)) Arrive();

            // Measured from the last progress, not from the start, so a player who is moving is left alone.
            if (BlackoutRunLogic.ShouldNudge(sinceProgress, nudges, Elapsed))
            {
                Say(BlackoutRunLogic.NudgeLine(nudges), once: false);
                nudges++;
                sinceProgress = 0f;
            }

            var next = BlackoutRunLogic.Next(State, Total - Reached, Elapsed, timeLimit);
            if (next != State) Finish(next);
        }

        void Arrive()
        {
            Reached++;
            sinceProgress = 0f;
            saidClose = false;
            nudges = 0;                      // they are clearly getting it; stop escalating
            Guidance();

            // Its own cue, not a borrowed one: in the dark, the power-up sound means "the lights are coming
            // back", so using it here would read as the run having ended. 2D, because it is the run telling the
            // player something rather than a thing in the room.
            Soundscape.Play("dark.objective");

            if (Reached < Total) Say(BlackoutRunLogic.LineOrient, once: false);
        }

        void Finish(RunState outcome)
        {
            State = outcome;
            int bumps = BlackoutProximity.BumpCount;
            int pings = SonarPing.PingCount;
            LastScore = BlackoutRunLogic.Score(Elapsed, bumps, pings);
            LastSummary = BlackoutRunLogic.Summary(outcome, Elapsed, bumps, pings);

            Say(outcome == RunState.Complete ? BlackoutRunLogic.LineDone : BlackoutRunLogic.LineFailed);
            Debug.Log($"[BlackoutRun] {LastSummary}  ({Reached}/{Total} objectives)");

            Teardown();
            BlackoutMode.End();
        }

        // ---------------------------------------------------------------- the course

        /// <summary>
        /// Pick objectives from floor the player can actually reach.
        /// <para>
        /// Candidates are sampled on a polar grid around the player rather than over the area's bounding box:
        /// it needs no bounds, it is naturally centred on wherever the run was started, and every candidate is
        /// filtered through <see cref="TeleportSurfaces.Covers"/>, which already knows what is walkable. Then
        /// points are taken greedily farthest-first, so three objectives can never end up clustered in one
        /// corner — a course you do not have to turn around in is not a course.
        /// </para>
        /// </summary>
        bool BuildCourse()
        {
            points.Clear();
            var feet = origin.transform.position;
            var surfaces = TeleportSurfaces.Instance;

            var candidates = new List<Vector3>();
            for (float radius = minRange; radius <= maxRange; radius += 2f)
            {
                for (int step = 0; step < 16; step++)
                {
                    float angle = step * Mathf.PI * 2f / 16f;
                    var at = feet + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                    if (surfaces != null && !surfaces.Covers(at)) continue;
                    candidates.Add(at);
                }
            }

            // With no teleport surfaces (a solo scene without them), fall back to candidates straight ahead and
            // behind: worse, but a run that works beats a run that refuses.
            if (surfaces == null && candidates.Count == 0) return false;

            while (points.Count < objectives && candidates.Count > 0)
            {
                int best = -1;
                float bestScore = -1f;
                for (int i = 0; i < candidates.Count; i++)
                {
                    float nearest = Vector3.Distance(candidates[i], feet);
                    for (int j = 0; j < points.Count; j++)
                        nearest = Mathf.Min(nearest, Vector3.Distance(candidates[i], points[j]));
                    if (nearest <= bestScore) continue;
                    bestScore = nearest;
                    best = i;
                }

                if (best < 0 || bestScore < BlackoutRunLogic.MinObjectiveSpacing) break;
                points.Add(candidates[best]);
                candidates.RemoveAt(best);
            }

            if (points.Count == 0) return false;

            root = new GameObject("Blackout_Run_Objectives").transform;
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root.gameObject, gameObject.scene);
            for (int i = 0; i < points.Count; i++)
            {
                var go = new GameObject($"Objective_{i + 1}");
                go.transform.SetParent(root, false);
                go.transform.position = FloorAt(points[i]) + Vector3.up * 1.2f;   // about ear height
                beacons.Add(go.AddComponent<AudioBeacon>());
            }
            Guidance();
            return true;
        }

        /// <summary>
        /// Drop the objective onto the floor under it, so a beacon on a mezzanine or a step is at the height the
        /// player's ears will actually be rather than at the height the run started from.
        /// </summary>
        Vector3 FloorAt(Vector3 at)
        {
            var from = at + Vector3.up * 2f;
            if (Physics.Raycast(from, Vector3.down, out var hit, 6f, TeleportClearance.BlockingLayers(),
                    QueryTriggerInteraction.Ignore))
                return hit.point;
            return at;
        }

        /// <summary>Only the live objective ticks — several ticking beacons at once is noise, not guidance.</summary>
        void Guidance()
        {
            for (int i = 0; i < beacons.Count; i++)
                if (beacons[i] != null) beacons[i].SetGuidance(i == Reached);
        }

        float DistanceToObjective()
        {
            if (Reached >= points.Count) return -1f;         // -1, never 0: 0 would read as "arrived"
            var head = origin.Camera != null ? origin.Camera.transform.position : origin.transform.position;
            var target = points[Reached];
            head.y = target.y = 0f;                          // horizontal only; ear height is not distance
            return Vector3.Distance(head, target);
        }

        void Teardown()
        {
            beacons.Clear();
            points.Clear();
            if (root != null)
            {
                root.gameObject.SetActive(false);
                Destroy(root.gameObject);
            }
            root = null;
        }

        // ---------------------------------------------------------------- plumbing

        bool Find()
        {
            if (origin == null) origin = FindFirstObjectByType<XROrigin>();
            return origin != null;
        }

        /// <summary>
        /// Ask the Guide for a line. Found through <see cref="IGuideVoice"/> rather than Slot C's concrete
        /// class, so this compiles and runs whether or not her voice work has landed; an id she has not recorded
        /// yet logs one warning from her side and is otherwise harmless.
        /// </summary>
        void Say(string lineId, bool once = true)
        {
            if (once && !saidOnce.Add(lineId)) return;

            if (guide == null)
            {
                foreach (var behaviour in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
                {
                    if (behaviour is IGuideVoice found) { guide = found; break; }
                }
            }
            guide?.Play(lineId);
        }

        // ---------------------------------------------------------------- editor

        /// <summary>
        /// Start and stop a run from the component's gear menu in Play mode. The designed entry points are the
        /// start screen's BLACKOUT RUN row (Slot C's file) and the breaker; this exists so the mode can be
        /// exercised without either, and a context menu does not exist in a build.
        /// </summary>
        [ContextMenu("Blackout run: start")]
        void ContextStart() => Begin();

        [ContextMenu("Blackout run: abort")]
        void ContextAbort() => Abort();
    }
}
