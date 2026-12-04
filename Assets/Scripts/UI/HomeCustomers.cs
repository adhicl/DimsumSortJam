using System;
using System.Collections;
using System.Collections.Generic;
using Controllers;
using DG.Tweening;
using UnityEngine;
using Random = UnityEngine.Random;

namespace UI
{
    /// <summary>
    /// Animal customers who visit a home diorama, one or two at a time. Sits on the diorama's
    /// root, next to <see cref="HomeDecorDisplay"/>.
    ///
    /// Each visitor pops in at an edge of the island and then:
    /// - with no cart yet, strolls between a few spots and leaves;
    /// - once the chef is cooking at a cart, walks up to the counter, orders, takes the food
    ///   from the chef with a heart floating up, then leaves;
    /// - if a bench is out and a seat is free, sits there for a while before leaving.
    ///
    /// Customers walk around whatever decor is out (worked out from the props' bounds each
    /// time they set off), so new decor needs no extra setup. Runs in Play mode only.
    /// </summary>
    public class HomeCustomers : MonoBehaviour
    {
        [Serializable]
        public class Seat
        {
            [Tooltip("On the seat surface; its forward is the way a sitter faces. Usable while active in the hierarchy, so a seat on unbought decor is skipped.")]
            public Transform spot;
            [Tooltip("How far in front of the seat the customer stands before hopping on.")]
            public float approach = 0.35f;
            [Tooltip("Optional: where to stand before hopping on, when straight in front is blocked (e.g. by the cart).")]
            public Transform approachSpot;
        }

        private enum Anim { Idle, Walk, Receive, Sit }

        [SerializeField] private HomeDecorDisplay decor;
        [Tooltip("Customer models with an Animator that has the four states named below. One is picked at random per visit.")]
        [SerializeField] private GameObject[] customerPrefabs;
        [Tooltip("The diorama camera, which the heart icon turns to face.")]
        [SerializeField] private Camera viewCamera;

        [Header("Crowd")]
        [SerializeField] private int maxCustomers = 2;
        [SerializeField] private Vector2 firstVisitDelay = new Vector2(1f, 2.5f);
        [Tooltip("Seconds between one visitor arriving and the next.")]
        [SerializeField] private Vector2 visitGap = new Vector2(4f, 9f);

        [Header("Places")]
        [Tooltip("Island edges where customers pop in and out.")]
        [SerializeField] private Transform[] entryPoints;
        [Tooltip("Open spots to wander between.")]
        [SerializeField] private Transform[] strollPoints;
        [Tooltip("In front of the counter; its forward faces the cart. One customer at a time.")]
        [SerializeField] private Transform orderSpot;
        [SerializeField] private Seat[] seats;

        [Header("Behaviour")]
        [Tooltip("Degrees the animal rocks side to side while walking.")]
        [SerializeField] private float waddleAngle = 5f;
        [Tooltip("Seconds for one left-right-left waddle.")]
        [SerializeField] private float waddlePeriod = 0.5f;
        [SerializeField] private float walkSpeed = 0.55f;
        [SerializeField] private float turnSpeed = 540f;
        [Tooltip("Gap kept around props when walking.")]
        [SerializeField] private float clearance = 0.12f;
        [SerializeField] private Vector2Int strollStops = new Vector2Int(1, 3);
        [SerializeField] private Vector2 strollPause = new Vector2(0.8f, 2f);
        [SerializeField] private float orderTime = 1.2f;
        [SerializeField] private float receiveTime = 1.6f;
        [Range(0f, 1f)]
        [SerializeField] private float sitChance = 0.75f;
        [SerializeField] private Vector2 sitTime = new Vector2(4f, 7f);

        [Header("Animator states")]
        [SerializeField] private string idleState = "Idle";
        [SerializeField] private string walkState = "Walk";
        [SerializeField] private string receiveState = "Receive";
        [Tooltip("Uses Idle until a sitting animation exists.")]
        [SerializeField] private string sitState = "Sit";

        [Header("Effects")]
        [SerializeField] private Sprite loveIcon;
        [SerializeField] private float loveSize = 0.3f;
        [SerializeField] private float loveHeight = 1.2f;
        [SerializeField] private float loveRise = 0.55f;
        [Tooltip("Small puff where a customer pops in or out.")]
        [SerializeField] private GameObject popVfx;
        [SerializeField] private float popVfxScale = 0.035f;

        private class Visitor
        {
            public GameObject go;
            public Transform t;       // moves and turns
            public Transform model;   // the animal inside: wiggles, waddles and squashes
            public Animator animator;
            public Tween waddle;
            public int prefabIndex;
            public Seat seat;
        }

        private readonly List<Visitor> _visitors = new List<Visitor>();
        private Visitor _atCounter;
        private Transform _crowd;
        private bool _started;

        private void Start()
        {
            _started = true;
            Begin();
        }

        private void OnEnable()
        {
            if (_started) Begin();
        }

        private void OnDisable()
        {
            StopAllCoroutines();
            foreach (var v in _visitors)
            {
                if (v.go != null) Destroy(v.go);
            }
            _visitors.Clear();
            _atCounter = null;
        }

        private void Begin()
        {
            if (customerPrefabs == null || customerPrefabs.Length == 0 || entryPoints == null || entryPoints.Length == 0) return;
            if (_crowd == null)
            {
                _crowd = new GameObject("Customers (runtime)").transform;
                _crowd.SetParent(transform, false);
            }
            StartCoroutine(VisitLoop());
        }

        private IEnumerator VisitLoop()
        {
            yield return new WaitForSeconds(Random.Range(firstVisitDelay.x, firstVisitDelay.y));
            while (true)
            {
                if (_visitors.Count < maxCustomers && (decor == null || !decor.IsRevealing))
                {
                    var v = Spawn();
                    if (v != null) StartCoroutine(Visit(v));
                }
                yield return new WaitForSeconds(Random.Range(visitGap.x, visitGap.y));
            }
        }

        private Visitor Spawn()
        {
            // Prefer an animal that isn't already here.
            var options = new List<int>();
            for (int i = 0; i < customerPrefabs.Length; i++)
            {
                if (customerPrefabs[i] == null) continue;
                if (!_visitors.Exists(v => v.prefabIndex == i)) options.Add(i);
            }
            if (options.Count == 0)
            {
                for (int i = 0; i < customerPrefabs.Length; i++)
                {
                    if (customerPrefabs[i] != null) options.Add(i);
                }
            }
            if (options.Count == 0) return null;

            int index = options[Random.Range(0, options.Count)];
            // A plain holder walks and turns; the animal inside it is free to wiggle and waddle
            // without fighting the movement.
            var go = new GameObject(customerPrefabs[index].name);
            go.transform.SetParent(_crowd, false);
            GameObject model = Instantiate(customerPrefabs[index], go.transform, false);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            foreach (var child in go.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = gameObject.layer;

            var visitor = new Visitor
            {
                go = go,
                t = go.transform,
                model = model.transform,
                animator = model.GetComponentInChildren<Animator>(),
                prefabIndex = index,
            };
            _visitors.Add(visitor);
            return visitor;
        }

        private IEnumerator Visit(Visitor v)
        {
            // Decor can wall off parts of the island, so only edges with a way in are used.
            Vector3 centre = transform.position;
            Vector3 hub = orderSpot != null ? Ground(orderSpot.position) : centre;
            Transform entry = PickReachable(entryPoints, p => FindPath(Ground(p.position), hub) != null);
            v.t.position = Ground(entry.position);
            v.t.rotation = Quaternion.LookRotation(Flat(centre - v.t.position));
            yield return PopIn(v);

            if (CanOrder())
            {
                yield return Order(v);
            }
            else if (decor != null && decor.CanServe)
            {
                // The counter is busy: look around a little, then try again.
                yield return Stroll(v, 1);
                if (CanOrder()) yield return Order(v);
                else yield return Stroll(v, RandomStops());
            }
            else
            {
                yield return Stroll(v, RandomStops());
            }

            if (Random.value < sitChance)
            {
                Seat seat = FreeSeat(v.t.position);
                if (seat != null) yield return Sit(v, seat);
            }

            Transform exit = PickReachable(entryPoints, p => FindPath(v.t.position, Ground(p.position)) != null);
            yield return WalkTo(v, Ground(exit.position));
            yield return PopOut(v);
        }

        private int RandomStops() => Random.Range(strollStops.x, strollStops.y + 1);

        private bool CanOrder()
        {
            return orderSpot != null && _atCounter == null && decor != null && decor.CanServe;
        }

        private IEnumerator Order(Visitor v)
        {
            _atCounter = v;
            yield return WalkTo(v, Ground(orderSpot.position));
            yield return TurnTo(v, orderSpot.rotation);
            Play(v, Anim.Idle);

            // Ordering: a couple of eager little bobs at the counter.
            v.t.DOKill(true);
            v.t.DOPunchScale(new Vector3(0.06f, -0.08f, 0.06f), 0.35f, 4, 0.6f).SetLink(v.go);
            yield return new WaitForSeconds(orderTime * 0.5f);
            v.t.DOPunchScale(new Vector3(0.06f, -0.08f, 0.06f), 0.35f, 4, 0.6f).SetLink(v.go);
            yield return new WaitForSeconds(orderTime * 0.5f);

            float handOver = decor != null ? decor.ServeCustomer() : -1f;
            if (handOver > 0f)
            {
                yield return new WaitForSeconds(handOver);
                Play(v, Anim.Receive);
                Happy(v);
                ShowLove(v);
                yield return new WaitForSeconds(receiveTime);
            }
            Play(v, Anim.Idle);
            _atCounter = null;
        }

        private IEnumerator Stroll(Visitor v, int stops)
        {
            if (strollPoints == null || strollPoints.Length == 0) yield break;
            Transform last = null;
            for (int i = 0; i < stops; i++)
            {
                Transform here = last;
                Transform p = PickReachable(strollPoints, sp => sp != here && FindPath(v.t.position, Ground(sp.position)) != null, false);
                if (p == null) yield break;
                last = p;

                // A little wiggle so visits don't all stop on the same spot - unless it would
                // put them inside a prop.
                Vector3 target = Ground(p.position);
                Vector3 jittered = target + new Vector3(Random.Range(-0.1f, 0.1f), 0f, Random.Range(-0.1f, 0.1f));
                if (IsClear(jittered)) target = jittered;
                yield return WalkTo(v, target);
                // Look around a little: sometimes toward the camera, sometimes elsewhere.
                Vector3 look = viewCamera != null && Random.value < 0.5f
                    ? Flat(viewCamera.transform.position - v.t.position)
                    : Quaternion.Euler(0f, Random.Range(-120f, 120f), 0f) * v.t.forward;
                yield return TurnTo(v, Quaternion.LookRotation(look));
                yield return new WaitForSeconds(Random.Range(strollPause.x, strollPause.y));
            }
        }

        // A random point that passes the test; if none does, any point (or null if !fallback).
        private static Transform PickReachable(Transform[] points, Predicate<Transform> test, bool fallback = true)
        {
            var ok = new List<Transform>();
            foreach (var p in points)
            {
                if (p != null && test(p)) ok.Add(p);
            }
            if (ok.Count > 0) return ok[Random.Range(0, ok.Count)];
            if (!fallback) return null;
            var any = Array.FindAll(points, p => p != null);
            return any.Length > 0 ? any[Random.Range(0, any.Length)] : null;
        }

        private Seat FreeSeat(Vector3 from)
        {
            if (seats == null || (decor != null && decor.IsRevealing)) return null;
            var free = new List<Seat>();
            foreach (var seat in seats)
            {
                if (seat.spot == null || !seat.spot.gameObject.activeInHierarchy) continue;
                if (_visitors.Exists(o => o.seat == seat)) continue;
                if (FindPath(from, SeatFront(seat)) == null) continue;
                free.Add(seat);
            }
            return free.Count > 0 ? free[Random.Range(0, free.Count)] : null;
        }

        private IEnumerator Sit(Visitor v, Seat seat)
        {
            v.seat = seat;
            Vector3 front = SeatFront(seat);
            yield return WalkTo(v, front);
            if (seat.spot == null || !seat.spot.gameObject.activeInHierarchy) { v.seat = null; yield break; }

            // Face the seat, hop on, turn round, sit. The sit pose raises the body above the
            // feet as if on a chair, so the animal is lowered by that much to rest on the seat.
            yield return TurnTo(v, Quaternion.LookRotation(Flat(seat.spot.position - v.t.position)));
            yield return v.t.DOJump(seat.spot.position, 0.25f, 1, 0.4f).SetLink(v.go).WaitForCompletion();
            yield return TurnTo(v, Quaternion.LookRotation(Flat(seat.spot.forward)));
            float lift = SitLift(v);
            Play(v, Anim.Sit);
            if (lift > 0.001f)
                yield return v.t.DOMoveY(seat.spot.position.y - lift, 0.15f).SetEase(Ease.OutQuad).SetLink(v.go).WaitForCompletion();

            float until = Time.time + Random.Range(sitTime.x, sitTime.y);
            // Stand up early if the bench goes away (decor reset) - the seat would be gone.
            while (Time.time < until && seat.spot != null && seat.spot.gameObject.activeInHierarchy) yield return null;

            Play(v, Anim.Idle);
            v.t.DOKill();
            v.t.position = new Vector3(v.t.position.x, seat.spot.position.y, v.t.position.z);
            yield return TurnTo(v, Quaternion.LookRotation(Flat(front - v.t.position)));
            yield return v.t.DOJump(front, 0.2f, 1, 0.35f).SetLink(v.go).WaitForCompletion();
            v.seat = null;
        }

        private readonly Dictionary<int, float> _sitLift = new Dictionary<int, float>();

        // How far the sit pose lifts the body's lowest point above the feet, measured once per
        // animal from its sit clip. 0 if it has none (sitting then plays Idle on the seat).
        private float SitLift(Visitor v)
        {
            if (_sitLift.TryGetValue(v.prefabIndex, out float cached)) return cached;
            float lift = 0f;
            AnimationClip sit = null;
            if (v.animator != null && v.animator.runtimeAnimatorController != null)
            {
                foreach (var clip in v.animator.runtimeAnimatorController.animationClips)
                {
                    if (clip != null && clip.name.EndsWith(sitState)) sit = clip;
                }
            }
            var skin = v.go.GetComponentInChildren<SkinnedMeshRenderer>();
            if (sit != null && skin != null)
            {
                // Pose it for a moment (the Animator takes over again next frame) and find the
                // lowest vertex.
                sit.SampleAnimation(v.animator.gameObject, sit.length * 0.5f);
                var baked = new Mesh();
                skin.BakeMesh(baked, true);
                float lowest = float.MaxValue;
                foreach (var vertex in baked.vertices) lowest = Mathf.Min(lowest, skin.transform.TransformPoint(vertex).y);
                Destroy(baked);
                if (lowest < float.MaxValue) lift = Mathf.Max(0f, lowest - v.t.position.y);
            }
            _sitLift[v.prefabIndex] = lift;
            return lift;
        }

        private Vector3 SeatFront(Seat seat) => seat.approachSpot != null
            ? Ground(seat.approachSpot.position)
            : Ground(seat.spot.position + Flat(seat.spot.forward) * seat.approach);

        // ---------- movement ----------

        // Walks to target around the props that are out.
        private IEnumerator WalkTo(Visitor v, Vector3 target)
        {
            // No clear route (shouldn't happen - destinations are checked first): go straight.
            List<Vector3> path = FindPath(v.t.position, target) ?? new List<Vector3> { target };

            Play(v, Anim.Walk);
            StartWaddle(v);
            float speed = walkSpeed * Random.Range(0.92f, 1.08f);
            foreach (Vector3 point in path)
            {
                while (true)
                {
                    Vector3 to = point - v.t.position;
                    to.y = 0f;
                    if (to.magnitude < 0.01f) break;
                    Quaternion face = Quaternion.LookRotation(to);
                    v.t.rotation = Quaternion.RotateTowards(v.t.rotation, face, turnSpeed * Time.deltaTime);
                    // Slow down while turning sharply, so corners aren't skated round.
                    float facing = Mathf.Clamp01(Vector3.Dot(v.t.forward, to.normalized));
                    v.t.position = Vector3.MoveTowards(v.t.position, new Vector3(point.x, v.t.position.y, point.z), speed * Mathf.Lerp(0.25f, 1f, facing) * Time.deltaTime);
                    yield return null;
                }
            }
            StopWaddle(v);
            Play(v, Anim.Idle);
        }

        private IEnumerator TurnTo(Visitor v, Quaternion rotation)
        {
            Quaternion flat = Quaternion.Euler(0f, rotation.eulerAngles.y, 0f);
            while (Quaternion.Angle(v.t.rotation, flat) > 1f)
            {
                v.t.rotation = Quaternion.RotateTowards(v.t.rotation, flat, turnSpeed * 0.6f * Time.deltaTime);
                yield return null;
            }
            v.t.rotation = flat;
        }

        private struct Box
        {
            public Vector2 min, max;
            public bool Contains(Vector2 p) => p.x > min.x && p.x < max.x && p.y > min.y && p.y < max.y;
        }

        // Footprints of everything standing on the island right now, padded by `clearance`.
        private List<Box> Obstacles()
        {
            var boxes = new List<Box>();
            float ground = transform.position.y;
            foreach (Transform group in transform)
            {
                if (!group.gameObject.activeInHierarchy || group == _crowd) continue;
                foreach (Transform prop in group)
                {
                    if (!prop.gameObject.activeInHierarchy) continue;
                    bool any = false;
                    Bounds b = default(Bounds);
                    foreach (var r in prop.GetComponentsInChildren<Renderer>())
                    {
                        if (r is ParticleSystemRenderer) continue;
                        if (!any) { b = r.bounds; any = true; }
                        else b.Encapsulate(r.bounds);
                    }
                    // Skip the ground itself and things hung overhead (lanterns).
                    if (!any || b.size.x > 3f || b.min.y > ground + 0.6f) continue;
                    boxes.Add(new Box
                    {
                        min = new Vector2(b.min.x - clearance, b.min.z - clearance),
                        max = new Vector2(b.max.x + clearance, b.max.z + clearance),
                    });
                }
            }
            return boxes;
        }

        private bool IsClear(Vector3 point)
        {
            Vector2 p = XZ(point);
            return !Obstacles().Exists(box => box.Contains(p));
        }

        // Shortest route over the stroll, entry and counter spots that doesn't cut through a
        // prop. A leg may leave or enter a footprint it starts or ends in (stepping off a bench,
        // walking up to its front). Null if there is no way through.
        private List<Vector3> FindPath(Vector3 from, Vector3 to)
        {
            var boxes = Obstacles();

            var nodes = new List<Vector3> { from, to };
            AddNodes(nodes, strollPoints);
            AddNodes(nodes, entryPoints);
            if (orderSpot != null) nodes.Add(Ground(orderSpot.position));
            nodes.RemoveAll(n => n != from && n != to && boxes.Exists(box => box.Contains(XZ(n))));

            int count = nodes.Count;
            var dist = new float[count];
            var prev = new int[count];
            var done = new bool[count];
            for (int i = 0; i < count; i++) { dist[i] = float.MaxValue; prev[i] = -1; }
            dist[0] = 0f;

            for (int step = 0; step < count; step++)
            {
                int u = -1;
                for (int i = 0; i < count; i++)
                {
                    if (!done[i] && dist[i] < float.MaxValue && (u < 0 || dist[i] < dist[u])) u = i;
                }
                if (u < 0 || u == 1) break;
                done[u] = true;
                for (int w = 0; w < count; w++)
                {
                    if (done[w] || w == u) continue;
                    if (Blocked(XZ(nodes[u]), XZ(nodes[w]), boxes)) continue;
                    float d = dist[u] + Vector3.Distance(nodes[u], nodes[w]);
                    if (d < dist[w]) { dist[w] = d; prev[w] = u; }
                }
            }

            if (prev[1] < 0) return null;
            var path = new List<Vector3>();
            for (int i = 1; i != 0; i = prev[i]) path.Add(nodes[i]);
            path.Reverse();
            return path;
        }

        private void AddNodes(List<Vector3> nodes, Transform[] points)
        {
            if (points == null) return;
            foreach (var p in points)
            {
                if (p != null) nodes.Add(Ground(p.position));
            }
        }

        private static bool Blocked(Vector2 a, Vector2 b, List<Box> boxes)
        {
            foreach (var box in boxes)
            {
                if (box.Contains(a) || box.Contains(b)) continue;
                if (SegmentHitsBox(a, b, box)) return true;
            }
            return false;
        }

        // Slab test: does the segment a-b pass through the box?
        private static bool SegmentHitsBox(Vector2 a, Vector2 b, Box box)
        {
            Vector2 d = b - a;
            float t0 = 0f, t1 = 1f;
            for (int axis = 0; axis < 2; axis++)
            {
                float origin = axis == 0 ? a.x : a.y;
                float dir = axis == 0 ? d.x : d.y;
                float lo = axis == 0 ? box.min.x : box.min.y;
                float hi = axis == 0 ? box.max.x : box.max.y;
                if (Mathf.Abs(dir) < 1e-6f)
                {
                    if (origin <= lo || origin >= hi) return false;
                    continue;
                }
                float ta = (lo - origin) / dir, tb = (hi - origin) / dir;
                if (ta > tb) { float s = ta; ta = tb; tb = s; }
                t0 = Mathf.Max(t0, ta);
                t1 = Mathf.Min(t1, tb);
                if (t0 >= t1) return false;
            }
            return true;
        }

        private Vector3 Ground(Vector3 p) => new Vector3(p.x, transform.position.y, p.z);
        private static Vector2 XZ(Vector3 p) => new Vector2(p.x, p.z);
        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude < 1e-6f ? Vector3.forward : v;
        }

        // ---------- look ----------

        private void Play(Visitor v, Anim anim)
        {
            if (v.animator == null || !v.animator.isActiveAndEnabled) return;
            string state = anim == Anim.Walk ? walkState : anim == Anim.Receive ? receiveState : anim == Anim.Sit ? sitState : idleState;
            int hash = Animator.StringToHash(state);
            if (!v.animator.HasState(0, hash)) hash = Animator.StringToHash(idleState);
            // Restarting the same looping state every leg would make it stutter.
            if (anim != Anim.Receive && v.animator.GetCurrentAnimatorStateInfo(0).shortNameHash == hash) return;
            v.animator.CrossFadeInFixedTime(hash, 0.12f, 0);
        }

        // Sways side to side once: a hello, a goodbye, or a happy shiver.
        private static void Wiggle(Visitor v, float degrees, float duration)
        {
            if (v.model == null) return;
            v.model.DOKill(true);
            v.model.DOPunchRotation(new Vector3(0f, 0f, degrees), duration, 6, 0.6f).SetLink(v.go);
        }

        // Receiving the food: a hop and a happy wiggle.
        private static void Happy(Visitor v)
        {
            if (v.model == null) return;
            v.model.DOKill(true);
            DOTween.Sequence().SetLink(v.go)
                .Append(v.model.DOLocalJump(Vector3.zero, 0.12f, 1, 0.35f))
                .Join(v.model.DOPunchScale(new Vector3(-0.06f, 0.12f, -0.06f), 0.35f, 4, 0.5f))
                .Append(v.model.DOPunchRotation(new Vector3(0f, 0f, 14f), 0.6f, 7, 0.6f));
        }

        // A gentle side-to-side waddle while walking; also starts with a small eager hop.
        private void StartWaddle(Visitor v)
        {
            if (v.model == null) return;
            StopWaddle(v);
            v.model.DOPunchScale(new Vector3(-0.04f, 0.08f, -0.04f), 0.25f, 4, 0.5f).SetLink(v.go);
            v.model.localRotation = Quaternion.Euler(0f, 0f, -waddleAngle);
            v.waddle = v.model.DOLocalRotate(new Vector3(0f, 0f, waddleAngle), waddlePeriod * 0.5f)
                .SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetLink(v.go);
        }

        private static void StopWaddle(Visitor v)
        {
            if (v.waddle == null) return;
            v.waddle.Kill();
            v.waddle = null;
            if (v.model != null) v.model.DOLocalRotateQuaternion(Quaternion.identity, 0.15f).SetLink(v.go);
        }

        private IEnumerator PopIn(Visitor v)
        {
            Play(v, Anim.Idle);
            Vector3 scale = v.t.localScale;
            v.t.localScale = Vector3.zero;
            SpawnVfx(popVfx, v.t.position + Vector3.up * 0.2f, popVfxScale);
            yield return v.t.DOScale(scale, 0.35f).SetEase(Ease.OutBack).SetLink(v.go).WaitForCompletion();
            // Lands with a squash and a little "hello" wiggle.
            Wiggle(v, 12f, 0.5f);
            v.model.DOPunchScale(new Vector3(0.08f, -0.12f, 0.08f), 0.35f, 5, 0.6f).SetLink(v.go);
        }

        private IEnumerator PopOut(Visitor v)
        {
            Play(v, Anim.Idle);
            StopWaddle(v);
            // A goodbye wiggle before vanishing.
            Wiggle(v, 14f, 0.45f);
            yield return new WaitForSeconds(0.35f);
            v.t.DOKill(true);
            SpawnVfx(popVfx, v.t.position + Vector3.up * 0.2f, popVfxScale);
            yield return v.t.DOScale(Vector3.zero, 0.25f).SetEase(Ease.InBack).SetLink(v.go).WaitForCompletion();
            _visitors.Remove(v);
            if (_atCounter == v) _atCounter = null;
            Destroy(v.go);
        }

        // A heart pops up above the customer's head, floats up and fades.
        private void ShowLove(Visitor v)
        {
            if (SoundController.Instance != null) SoundController.Instance.PlayLoveClip();
            if (loveIcon == null) return;

            var go = new GameObject("Love");
            go.layer = gameObject.layer;
            go.transform.SetParent(_crowd, false);
            go.transform.position = v.t.position + Vector3.up * loveHeight;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = loveIcon;
            sr.sortingOrder = 10;

            float size = loveSize / Mathf.Max(0.01f, loveIcon.bounds.size.y);
            Transform t = go.transform;
            t.localScale = Vector3.zero;
            float born = Time.time;
            DOTween.Sequence().SetLink(go)
                .Append(t.DOScale(size, 0.3f).SetEase(Ease.OutBack))
                .Join(t.DOMoveY(t.position.y + loveRise, 1.2f).SetEase(Ease.OutSine))
                .Insert(0.8f, sr.DOFade(0f, 0.4f))
                // Faces the camera, with a gentle wobble.
                .OnUpdate(() =>
                {
                    Quaternion face = viewCamera != null ? viewCamera.transform.rotation : Quaternion.identity;
                    t.rotation = face * Quaternion.Euler(0f, 0f, Mathf.Sin((Time.time - born) * 9f) * 10f);
                })
                .OnComplete(() => Destroy(go));
        }

        private void SpawnVfx(GameObject prefab, Vector3 position, float scale)
        {
            if (prefab == null) return;
            GameObject fx = Instantiate(prefab, position, prefab.transform.rotation, transform);
            fx.transform.localScale = prefab.transform.localScale * scale;
            foreach (var child in fx.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = gameObject.layer;

            float life = 2f;
            foreach (var ps in fx.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = ps.main;
                main.loop = false;
                life = Mathf.Max(life, main.duration + main.startLifetime.constantMax);
            }
            Destroy(fx, life);
        }
    }
}
