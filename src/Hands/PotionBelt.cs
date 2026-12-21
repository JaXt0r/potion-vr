using System.Collections;
using System.Collections.Generic;
using Il2Cpp;
using Il2CppCodeBase.Components.Hero;
using Il2CppCodeBase.Components.Potions;
using Il2CppCodeBase.Components.Slots;
using MelonLoader;
using PotionVR.Input;
using PotionVR.Rig;
using UnityEngine;
using NVec = System.Numerics.Vector3;

namespace PotionVR.Hands
{
    /// <summary>
    /// The potion belt (HandMode = belt). The bottles the hero carries (hand row, then apron rows) hang at the waist;
    /// either hand takes one out with its grip and puts it back by letting go. A bottle in a hand:
    ///  - tilted over the other hand's bottle pours into it (the game's hand-slot pour: validated, animated, co-op synced),
    ///  - tilted towards a vat or shelved bottle pours there (the tilt gesture, aimed from that hand),
    ///  - let go next to a free shelf slot is shelved there, let go during a fast swing is thrown.
    /// An empty hand closing on a bottle in the world grabs it (the game's own grab, aimed at that bottle).
    ///
    /// Everything that changes the game goes through the game's actions (Interact, Drop, hand slots, select); the
    /// belt itself is drawn by moving the bottles for rendering only (restored at the end of the frame), like HandView.
    /// </summary>
    internal static class PotionBelt
    {
        public static readonly BeltSettings S = new();
        /// <summary>Bottle size relative to the same bottle on a shelf (setting BottleScale).</summary>
        static float BottleScale => Settings.BottleScale;
        /// <summary>Bottle pivot relative to the grip pose (controller space): the bottle stands in the fist (setting BottleOffset*).</summary>
        static Vector3 HoldOffset => Settings.BottleOffset;
        /// <summary>Mouth above the pivot.</summary>
        public const float MouthHeight = 0.13f;
        static float ShelveRadius => Settings.ShelveRadius;
        static float GrabRadius => Settings.GrabRadius;
        static float ThrowSpeed => Settings.ThrowSpeed;

        public static bool Enabled => Settings.HandMode == "belt";
        public static bool Active { get; private set; }

        sealed class Side
        {
            public bool Right;
            public readonly BeltHand Hand = new();
            public PotionFacade Potion;
            public Vector3 LastPos, Velocity; // tracking space
            public bool HasLast;
            public PotionFacade Grabbing; // a world grab in progress
            public float GrabUntil;
            public bool GrabPressed;
            public readonly HashSet<System.IntPtr> Before = new();
            public float Tilt;
            public bool InReach; // empty and open hand with a belt or world bottle to close on
            public PotionFacade Target; // the world bottle closing this hand would take now (outlined)
            public PotionFacade Away; // left the hand row while held (a pour animation): back into the hand if still gripped
            public float AwayUntil;
        }

        /// <summary>For the hand markers: is this hand empty and open with a bottle in reach?</summary>
        public static bool InReach(bool right) => Active && SideOf(right).InReach;
        /// <summary>Is this hand holding (or grabbing) something?</summary>
        public static bool Busy(bool right) => Active && (SideOf(right).Potion != null || SideOf(right).Grabbing != null || SideOf(right).Hand.Gripped);

        static readonly Side Left = new() { Right = false }, Right = new() { Right = true };
        static readonly BodyYaw Body = new();
        static readonly List<NVec> Slots = new();
        static readonly List<PotionFacade> Potions = new();
        static int _handCount;
        static HeroHandSlotResolver _resolver;
        static UnityEngine.Object _resolverOwner;
        static float _worldScale = -1f;
        static readonly ButtonPulse Interact = new();

        // Shelving and pour bookkeeping
        static PotionFacade _shelving;
        static SlotFacade _shelveSlot;
        static float _shelveUntil;
        static bool _shelvePressed;
        static (PotionFacade src, PotionFacade dst, int before, float at, bool right) _pourCheck;
        static bool _pourDone;

        /// <summary>For tests: what each hand holds and the last events.</summary>
        public static string Describe() =>
            $"belt={Potions.Count} (hand {_handCount}) left={Name(Left.Potion)}{(Left.Grabbing != null ? "+grabbing" : "")} right={Name(Right.Potion)}{(Right.Grabbing != null ? "+grabbing" : "")} bodyYaw={Body.Value:F0} last={LastEvent}";
        public static string LastEvent = "-";

        static string Name(PotionFacade p) => p != null ? $"{p.name}#{p.Uid}" : "-";

        static HeroHandSlotResolver Resolver
        {
            get
            {
                var hero = VRRig.Hero;
                if (hero == null)
                    return null;
                if (_resolver == null || _resolverOwner != hero)
                {
                    _resolver = hero.GetComponentInChildren<HeroHandSlotResolver>();
                    _resolverOwner = hero;
                }
                return _resolver;
            }
        }

        static Side SideOf(bool right) => right ? Right : Left;

        /// <summary>
        /// Index of this bottle among the carried ones, by native object: the game takes a bottle out of the hand row
        /// while it pours from it and puts it back, and the list then hands out a new managed wrapper for it, which
        /// List.IndexOf (managed Equals) does not match.
        /// </summary>
        static int IndexOf(PotionFacade p)
        {
            if (p == null)
                return -1;
            var ptr = p.Pointer;
            for (var i = 0; i < Potions.Count; i++)
                if (Potions[i] != null && Potions[i].Pointer == ptr)
                    return i;
            return -1;
        }

        /// <summary>Belt pivot of index i in the world (tests).</summary>
        public static bool TryGetSlotWorld(int i, out Vector3 world)
        {
            world = default;
            if (i < 0 || i >= Slots.Count)
                return false;
            world = VRRig.TrackingToWorld(ToU(Slots[i]));
            return true;
        }

        /// <summary>Belt pivot of index i in tracking space plus the bottle centre height (tests: where to put a hand).</summary>
        public static bool TryGetSlotTracking(int i, out Vector3 tracking)
        {
            tracking = default;
            if (i < 0 || i >= Slots.Count)
                return false;
            tracking = ToU(Slots[i]) + Vector3.up * S.CenterHeight;
            return true;
        }

        /// <summary>The hand holding a bottle and tilting it the most (for the tilt gesture), if any.</summary>
        public static bool TryGetTilting(out bool right, out float tilt, out PotionFacade potion, out PotionFacade over)
        {
            right = false;
            tilt = 0f;
            potion = over = null;
            if (!Active)
                return false;
            Side best = null;
            foreach (var s in new[] { Left, Right })
                if (s.Potion != null && (best == null || s.Tilt > best.Tilt))
                    best = s;
            if (best == null)
                return false;
            right = best.Right;
            tilt = best.Tilt;
            potion = best.Potion;
            over = PourTargetUnder(best);
            return true;
        }

        /// <summary>Per frame in gameplay, before the gamepad is sent.</summary>
        public static void Tick(ref PadOut pad, float dt)
        {
            Active = Enabled && VRMod.Active && VRRig.DrivesHero && GameState.InGameplay;
            var d = AimTracker.Data;
            if (!Active || d == null)
            {
                Reset();
                if (Interact.Tick())
                    pad.Buttons |= PadButton.West;
                return;
            }

            // What the hero carries, hand row then apron.
            Potions.Clear();
            for (var i = 0; i < d.HeldPotions.Count; i++)
                Potions.Add(d.HeldPotions._innerList[i]);
            _handCount = Potions.Count;
            for (var i = 0; i < d.ApronPotions.Count; i++)
                Potions.Add(d.ApronPotions._innerList[i]);

            var head = VRInput.HeadPosition;
            Body.Update(VRRig.Flat(VRInput.HeadRotation), dt, S);
            BeltMath.Layout(ToN(head), Body.Value, _handCount, Potions.Count - _handCount, S, Slots);

            foreach (var s in new[] { Left, Right })
                Resync(s);
            foreach (var s in new[] { Left, Right })
                UpdateSide(s, dt);

            UpdateShelving();
            CheckPour();
            CheckPutDown();
            KeepSelection(d);
            KeepDown(d);
            AimRaise(d);

            if (Interact.Tick())
                pad.Buttons |= PadButton.West;
        }

        static void Reset()
        {
            foreach (var s in new[] { Left, Right })
            {
                s.Hand.Drop();
                s.Potion = s.Grabbing = s.Target = s.Away = null;
                s.HasLast = false;
            }
            HandHighlight.Clear();
            ControllerAim.Override = false;
            ControllerAim.AimHandRight = null;
            _shelving = null;
            _aimRaised = null;
            Body.Reset();
        }

        /// <summary>Follow the hand's bottle through index changes; forget it once it left the hero.</summary>
        static void Resync(Side s)
        {
            if (s.Grabbing != null)
            {
                // Press Interact once the game's aim is on a grabbable bottle (the override takes a frame to land).
                if (!s.GrabPressed && AimTracker.Target == eAimTarget.GrabbablePotion)
                {
                    s.GrabPressed = true;
                    Interact.Request();
                }
                // The game may hand over a neighbour of the bottle reached for (a pile): take whichever is new.
                var gi = IndexOf(s.Grabbing);
                for (var k = 0; gi < 0 && k < Potions.Count; k++)
                    if (Potions[k] != null && !s.Before.Contains(Potions[k].Pointer))
                        gi = k;
                if (gi >= 0)
                {
                    s.Grabbing = Potions[gi];
                    s.Potion = s.Grabbing;
                    s.Grabbing = null;
                    s.Hand.Hold(gi);
                    ControllerAim.Override = false;
                    VRInput.Haptic(s.Right, 0.5f, 0.06f);
                    Event($"{Hand(s)} grabbed {Name(s.Potion)} from the world");
                }
                else if (Time.unscaledTime > s.GrabUntil)
                {
                    Event($"{Hand(s)} grab of {Name(s.Grabbing)} refused (aim {AimTracker.Target} on {AimTracker.Focused}, pressed {s.GrabPressed})");
                    s.Grabbing = null;
                    s.Hand.GrabFailed();
                    ControllerAim.Override = false;
                    Buzz2(s.Right);
                }
            }
            if (s.Potion == null && s.Away != null)
            {
                // The game takes a bottle out of the hand row while it pours from it, then puts it back: into the hand
                // again if that hand still grips (and the other hand did not take it meanwhile).
                var ai = IndexOf(s.Away);
                if (!s.Hand.Gripped || s.Grabbing != null || Time.unscaledTime > s.AwayUntil || SideOf(!s.Right).Potion == s.Away)
                    s.Away = null;
                else if (ai >= 0 && ai != SideOf(!s.Right).Hand.Holding)
                {
                    s.Potion = s.Away;
                    s.Away = null;
                    s.Hand.Hold(ai);
                    Event($"{Hand(s)}: {Name(s.Potion)} came back to the hand (belt {ai})");
                }
            }
            if (s.Potion == null)
                return;
            var i = IndexOf(s.Potion);
            if (i < 0)
            {
                Event($"{Hand(s)}: {Name(s.Potion)} left the belt");
                s.Away = s.Potion;
                s.AwayUntil = Time.unscaledTime + 6f;
                s.Potion = null;
                s.Hand.Drop();
            }
            else if (i != s.Hand.Holding)
                s.Hand.Hold(i);
        }

        static void UpdateSide(Side s, float dt)
        {
            var h = s.Right ? VRInput.Right : VRInput.Left;
            if (!h.Tracked)
            {
                s.HasLast = false;
                s.Target = null;
                HandHighlight.Set(s.Right, null);
                return;
            }
            if (s.HasLast && dt > 0f)
                s.Velocity = Vector3.Lerp(s.Velocity, (h.Position - s.LastPos) / dt, 0.6f);
            s.LastPos = h.Position;
            s.HasLast = true;
            s.Tilt = Vector3.Angle(h.Rotation * Vector3.up, Vector3.up);

            var other = SideOf(!s.Right);
            UpdateReach(s, h, other.Hand.Holding);
            var ev = s.Hand.Update(h.Grip, ToN(GripCenter(h)), Slots, other.Hand.Holding, S, out var slot);
            switch (ev)
            {
                case HandEvent.Take:
                    s.Potion = Potions[slot];
                    VRInput.Haptic(s.Right, 0.3f, 0.03f);
                    Event($"{Hand(s)} took {Name(s.Potion)} (belt {slot})");
                    if (AimTracker.Data != null && AimTracker.Data.RaisedPotion.Value == null)
                        SelectFor(s.Potion); // the last bottle taken is the game's selected one
                    break;
                case HandEvent.GrabWorld:
                    TryWorldGrab(s, h);
                    break;
                case HandEvent.Release:
                    Release(s, slot);
                    break;
            }
        }

        static Vector3 GripCenter(in HandState h) => h.Position;

        /// <summary>Reach feedback: a light tick when an open, empty hand comes within grabbing distance of a bottle.</summary>
        static void UpdateReach(Side s, in HandState h, int takenByOther)
        {
            var was = s.InReach;
            s.InReach = false;
            s.Target = null;
            if (s.Potion == null && s.Grabbing == null && !s.Hand.Gripped)
            {
                var c = ToN(GripCenter(h));
                for (var i = 0; i < Slots.Count && !s.InReach; i++)
                    s.InReach = i != takenByOther && NVec.Distance(c, Slots[i] + new NVec(0f, S.CenterHeight, 0f)) <= S.TakeRadius;
                if (!s.InReach)
                {
                    // The same choice as closing the hand makes (TryWorldGrab): under the hand, else at the laser.
                    s.Target = WorldBottleAt(VRRig.TrackingToWorld(GripCenter(h)));
                    s.InReach = s.Target != null;
                    if (s.Target == null)
                        s.Target = LaserBottle(h);
                }
            }
            HandHighlight.Set(s.Right, s.Target);
            if (s.InReach && !was)
                VRInput.Haptic(s.Right, 0.12f, 0.015f);
        }

        /// <summary>The nearest loose or shelved bottle within grabbing distance of this world point, if any.</summary>
        static PotionFacade WorldBottleAt(Vector3 center)
        {
            PotionFacade best = null;
            var bestDist = float.MaxValue;
            foreach (var c in Physics.OverlapSphere(center, GrabRadius, Physics.DefaultRaycastLayers | (1 << 8), QueryTriggerInteraction.Ignore))
            {
                var p = c != null ? c.GetComponentInParent<PotionFacade>() : null;
                if (p == null || IndexOf(p) >= 0 || p.IsViewModel)
                    continue;
                var dist = (c.ClosestPoint(center) - center).sqrMagnitude;
                if (dist < bestDist)
                {
                    best = p;
                    bestDist = dist;
                }
            }
            return best;
        }

        /// <summary>Remote grab reach along the laser (metres), like the drawn aim ray.</summary>
        const float LaserReach = 3.5f;

        /// <summary>Aim assist for the remote grab: a bottle this close to the laser counts (metres).</summary>
        const float LaserAssist = 0.05f;
        /// <summary>Farther away the assist widens: tan(2.5 degrees) per metre.</summary>
        const float LaserAssistSlope = 0.044f;

        /// <summary>
        /// The loose or shelved bottle this hand's laser points at, if any: the first bottle on the ray, else (aim assist,
        /// a small bottle a few metres away is hard to hit with a thin ray) the nearest one within a few centimetres of
        /// it, in front of the first wall, shelf or table it hits.
        /// </summary>
        static PotionFacade LaserBottle(in HandState h)
        {
            var origin = VRRig.TrackingToWorld(h.AimPosition);
            var dir = VRRig.TrackingToWorld(h.AimRotation) * Vector3.forward;
            const int mask = Physics.DefaultRaycastLayers | (1 << 8);
            var reach = LaserReach;
            var direct = FirstBottle(Physics.RaycastAll(origin, dir, LaserReach, mask, QueryTriggerInteraction.Ignore), ref reach);
            if (direct != null)
                return direct;
            // Aim assist (SphereCast is stripped from this build): the bottle closest to the ray, in front of what it hit.
            RefreshCandidates();
            var best = -1;
            var bestAlong = float.MaxValue;
            for (var i = 0; i < _candidates.Count; i++)
            {
                var c = _candidates[i].Center;
                var along = Vector3.Dot(c - origin, dir);
                if (along <= 0f || along >= reach || along >= bestAlong)
                    continue;
                var allowed = Mathf.Max(LaserAssist, along * LaserAssistSlope);
                if ((origin + dir * along - c).sqrMagnitude <= allowed * allowed)
                {
                    best = i;
                    bestAlong = along;
                }
            }
            if (best < 0)
                return null;
            var p = _candidates[best].Potion;
            return p != null && IndexOf(p) < 0 && !p.IsViewModel ? p : null;
        }

        /// <summary>Bottles in the world and their centres, for the laser's aim assist (refreshed twice a second: it runs every frame for both hands).</summary>
        static readonly List<(PotionFacade Potion, Vector3 Center)> _candidates = new();
        static float _candidatesAt = -1f;

        static void RefreshCandidates()
        {
            if (Time.unscaledTime < _candidatesAt)
                return;
            _candidatesAt = Time.unscaledTime + 0.5f;
            _candidates.Clear();
            foreach (var p in Object.FindObjectsByType<PotionFacade>(FindObjectsSortMode.None))
            {
                if (p == null || IndexOf(p) >= 0 || p.IsViewModel)
                    continue;
                var c = p.GetComponentInChildren<Collider>() is { } col && col != null ? col.bounds.center : p.transform.position;
                _candidates.Add((p, c));
            }
        }

        /// <summary>The nearest of our hits that is a bottle not carried by the hero; stops at the first solid hit (reach).</summary>
        static PotionFacade FirstBottle(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<RaycastHit> raw, ref float reach)
        {
            var hits = new List<RaycastHit>();
            foreach (var hit in raw)
                hits.Add(hit);
            hits.Sort((a, b) => a.distance.CompareTo(b.distance));
            var hero = VRRig.Hero != null ? VRRig.Hero.transform : null;
            foreach (var hit in hits)
            {
                if (hit.collider == null || (hero != null && hit.collider.transform.IsChildOf(hero)))
                    continue; // the player's own body
                if (hit.distance <= 0f)
                    continue; // a sphere cast starting inside something
                var p = hit.collider.GetComponentInParent<PotionFacade>();
                if (p == null)
                {
                    reach = hit.distance; // a wall, shelf or table is in the way
                    return null;
                }
                if (IndexOf(p) >= 0 || p.IsViewModel)
                    continue; // our own bottles (belt, hands)
                return p;
            }
            return null;
        }

        static bool TestHarnessActive => Settings.TestScript != null;

        static string LaserFirstHit(in HandState h)
        {
            var origin = VRRig.TrackingToWorld(h.AimPosition);
            var dir = VRRig.TrackingToWorld(h.AimRotation) * Vector3.forward;
            return AimRay.RaycastWorld(origin, dir, LaserReach, Physics.DefaultRaycastLayers | (1 << 8), out var hit)
                ? $"{Diagnostics.Path(hit.collider.transform)} at {hit.distance:F2} m{NearestToRay(origin, dir)}" : $"nothing{NearestToRay(origin, dir)}";
        }

        static string NearestToRay(Vector3 origin, Vector3 dir)
        {
            PotionFacade best = null;
            float bestOff = float.MaxValue, bestAlong = 0f;
            foreach (var p in Object.FindObjectsByType<PotionFacade>(FindObjectsSortMode.None))
            {
                if (p == null || IndexOf(p) >= 0 || p.IsViewModel)
                    continue;
                var c = p.GetComponentInChildren<Collider>() is { } col && col != null ? col.bounds.center : p.transform.position;
                var along = Vector3.Dot(c - origin, dir);
                var off = (origin + dir * along - c).magnitude;
                if (along > 0f && off < bestOff)
                {
                    best = p;
                    bestOff = off;
                    bestAlong = along;
                }
            }
            return best != null ? $"; nearest bottle {Name(best)} {bestOff:F3} m off the ray at {bestAlong:F2} m" : "";
        }

        /// <summary>
        /// The trigger of this hand was pulled (lab, belt mode): the bottle in that hand becomes the selected one, so the
        /// game's Interact shelves (or pours) that bottle. True: the laser is on a table or the floor and the hand holds
        /// a bottle, so the press becomes the game's Drop there instead.
        /// </summary>
        public static bool TriggerPress(bool right)
        {
            if (!Active)
                return false;
            var s = SideOf(right);
            if (s.Potion == null)
                return false;
            if (IndexOf(s.Potion) < _handCount)
                SelectFor(s.Potion);
            var drop = AimTracker.Target == eAimTarget.DropSurface && IndexOf(s.Potion) < _handCount;
            Event($"{Hand(s)} trigger with {Name(s.Potion)}: {(drop ? "set down at the laser" : $"interact ({AimTracker.Target})")}");
            return drop;
        }

        /// <summary>Where a held bottle's pivot is, in the world.</summary>
        static void HeldPose(in HandState h, out Vector3 pos, out Quaternion rot)
        {
            rot = VRRig.TrackingToWorld(h.Rotation);
            pos = VRRig.TrackingToWorld(h.Position) + rot * HoldOffset;
        }

        static Vector3 Mouth(Side s)
        {
            var h = s.Right ? VRInput.Right : VRInput.Left;
            HeldPose(h, out var pos, out var rot);
            return pos + rot * MouthOffset(s.Potion);
        }

        static readonly Dictionary<System.IntPtr, Vector3> _mouths = new();

        /// <summary>
        /// The mouth of a bottle held in the hand, from its pivot, in the hand's frame (metres): the game's neck point,
        /// at the size the bottle is drawn in the hand. Beakers and bottles differ (a beaker is short and wide).
        /// </summary>
        static Vector3 MouthOffset(PotionFacade p)
        {
            if (p == null)
                return Vector3.up * MouthHeight;
            if (_mouths.TryGetValue(p.Pointer, out var known))
                return known * BottleScale;
            var offset = Vector3.up * MouthHeight;
            try
            {
                var neck = p.NeckLocalOffset;
                var scale = WorldScale();
                if (neck.sqrMagnitude > 1e-6f && scale > 0f)
                    offset = neck * scale;
                Log.Msg($"belt: mouth of {Name(p)}: neck {neck} x {scale:F3} = {offset} (default {MouthHeight})");
            }
            catch (System.Exception e) { Log.Warn($"belt: neck of {Name(p)}: {e.Message}"); }
            _mouths[p.Pointer] = offset;
            return offset * BottleScale;
        }

        /// <summary>The other hand's bottle, if this hand's tilted bottle pours over it.</summary>
        static PotionFacade PourTargetUnder(Side s)
        {
            var other = SideOf(!s.Right);
            if (s.Potion == null || other.Potion == null || s.Tilt < 60f)
                return null;
            var oh = other.Right ? VRInput.Right : VRInput.Left;
            HeldPose(oh, out var opos, out var orot);
            var top = opos + orot * MouthOffset(other.Potion);
            return BeltMath.PourOver(ToN(Mouth(s)), ToN(top), Settings.PourOverRadius) ? other.Potion : null;
        }

        // ---- world grab ----

        static void TryWorldGrab(Side s, in HandState h)
        {
            var center = VRRig.TrackingToWorld(GripCenter(h));
            var best = WorldBottleAt(center);
            if (best == null)
            {
                // Nothing under the hand: the bottle this hand's laser points at comes to the hand.
                var aimed = LaserBottle(h);
                if (aimed != null && DirectGrab(s, aimed))
                {
                    Event($"{Hand(s)} pulls {Name(aimed)} in with the laser");
                    return;
                }
                if (aimed != null)
                    s.Grabbing = null;
                else if (Settings.DebugInput || TestHarnessActive)
                    Event($"{Hand(s)} closed on nothing (laser: {LaserFirstHit(h)})");
                s.Hand.GrabFailed();
                if (aimed != null)
                    Buzz2(s.Right);
                return;
            }
            if (DirectGrab(s, best))
                return;
            // Fallback: aim the game's sensor at that bottle from the eye, and let the game grab it (it checks reach and room).
            var target = best.GetComponentInChildren<Collider>() is { } col ? col.bounds.center : best.transform.position;
            var eye = VRRig.Camera != null ? VRRig.Camera.transform.position : center + Vector3.up;
            ControllerAim.SetOverride(eye, Quaternion.LookRotation((target - eye).normalized, Vector3.up));
            BeginGrab(s, best);
            Event($"{Hand(s)} reaches for {Name(best)}");
        }

        /// <summary>
        /// The hand is on the bottle: take it with the game's own grab (the method its Interact ends in), into the hand
        /// row, or into the apron when the hand row is full. No aim, so neither other bottles in between nor the hero's
        /// reach matter: the player's arm is the reach. The game records the new rows (and the co-op mod syncs them).
        /// False: not done (the aim-based grab is tried instead).
        /// </summary>
        static bool DirectGrab(Side s, PotionFacade p)
        {
            var picker = VRRig.Hero != null ? VRRig.Hero._picker : null;
            if (picker == null || p.IsViewModel || p.IsFixture || p.IsAwayOnErrand || p.IsPouringOut || p.IsReceiving
                || p.IsDraining || p.IsHanging)
                return false;
            var slot = p.GetComponentInParent<SlotFacade>();
            BeginGrab(s, p);
            bool ok;
            string into;
            try
            {
                if (picker.HasHandRoom)
                {
                    into = "hand";
                    ok = picker.Grab(p, slot);
                }
                else if (picker.HasApronRoom)
                {
                    into = "apron";
                    ok = picker.GrabIntoApron(p, slot);
                }
                else
                {
                    Event($"{Hand(s)} grab of {Name(p)} refused: hand and apron full");
                    s.Grabbing = null;
                    s.Hand.GrabFailed();
                    Buzz2(s.Right);
                    return true;
                }
            }
            catch (System.Exception e)
            {
                Log.Warn($"belt: direct grab of {Name(p)} failed: {e.Message}");
                ok = false;
                into = "-";
            }
            if (!ok)
            {
                s.Grabbing = null;
                Event($"{Hand(s)}: direct grab of {Name(p)} not taken, trying the aimed grab");
                return false;
            }
            s.GrabPressed = true; // nothing to press: Resync hands the bottle over once it is in the row
            Event($"{Hand(s)} grabs {Name(p)}{(slot != null ? $" from {slot.name}" : "")} into the {into}");
            return true;
        }

        static void BeginGrab(Side s, PotionFacade p)
        {
            s.Before.Clear();
            foreach (var q in Potions)
                if (q != null)
                    s.Before.Add(q.Pointer);
            s.Grabbing = p;
            s.GrabPressed = false;
            s.GrabUntil = Time.unscaledTime + 1f;
        }

        // ---- release: throw, shelve, back to the belt, put down ----

        static void Release(Side s, int slot)
        {
            var p = s.Potion;
            s.Potion = null;
            if (p == null)
                return;
            var h = s.Right ? VRInput.Right : VRInput.Left;
            var velocity = VRRig.TrackingToWorldRotation * s.Velocity;
            var speed = velocity.magnitude;
            var index = IndexOf(p);
            var fromApron = index >= _handCount;
            if (index < 0)
                return;
            if (speed >= ThrowSpeed && !fromApron)
            {
                SelectFor(p);
                HandGestures.Throw(p, velocity);
                Event($"{Hand(s)} threw {Name(p)} at {speed:F1} m/s");
                return;
            }
            var freeSlot = FreeSlotNear(Mouth(s) - (VRRig.TrackingToWorld(h.Rotation) * Vector3.up) * (MouthHeight * 0.5f));
            if (freeSlot != null && _shelving == null)
            {
                if (DirectShelve(s, p, freeSlot, fromApron))
                    return;
                if (!fromApron)
                {
                    SelectFor(p);
                    _shelving = p;
                    _shelveSlot = freeSlot;
                    _shelveUntil = Time.unscaledTime + 1f;
                    _shelvePressed = false;
                    AimAt(freeSlot.transform.position + Vector3.up * 0.05f);
                    Event($"{Hand(s)} shelves {Name(p)} into {freeSlot.name} (aimed)");
                    return;
                }
            }
            if (Settings.LetGo == "drop" && !NearBelt(h) && PutDown(s, p, fromApron, h, velocity))
                return;
            VRInput.Haptic(s.Right, 0.2f, 0.02f);
            Event($"{Hand(s)} put {Name(p)} back (belt {slot})");
        }

        /// <summary>The hand is close to the belt: letting go there hangs the bottle back on it.</summary>
        static bool NearBelt(in HandState h)
        {
            var c = ToN(GripCenter(h));
            var r = Settings.BeltReturnRadius;
            foreach (var slot in Slots)
                if (NVec.Distance(c, slot + new NVec(0f, S.CenterHeight, 0f)) <= r)
                    return true;
            return false;
        }

        /// <summary>Shelve with the game's own method (also apron bottles). False: not done.</summary>
        static bool DirectShelve(Side s, PotionFacade p, SlotFacade slot, bool fromApron)
        {
            var picker = VRRig.Hero != null ? VRRig.Hero._picker : null;
            if (picker == null)
                return false;
            bool ok;
            try { ok = picker.ShelveInto(p, slot, fromApron, false); }
            catch (System.Exception e)
            {
                Log.Warn($"belt: shelving {Name(p)} failed: {e.Message}");
                ok = false;
            }
            Event($"{Hand(s)} shelves {Name(p)} into {slot.name}{(fromApron ? " from the apron" : "")}: {(ok ? "ok" : "refused")}");
            if (ok)
                VRInput.Haptic(s.Right, 0.4f, 0.05f);
            return ok;
        }

        /// <summary>
        /// Let go away from the belt and any free slot: the bottle leaves the hero's rows where the hand is, like the
        /// game's own drop does it (out of the carry row, under the dropped-bottles root, both recorded). Held upright
        /// and slowly just above a surface, it floats down onto that spot (the game's drop motion; loose bottles settle
        /// on their side, as with the game's own drop); otherwise it falls with the hand's velocity.
        /// False: not done (back to the belt).
        /// </summary>
        static bool PutDown(Side s, PotionFacade p, bool fromApron, in HandState h, Vector3 velocity)
        {
            var picker = VRRig.Hero != null ? VRRig.Hero._picker : null;
            if (picker == null)
                return false;
            HeldPose(h, out var pos, out var rot);
            var upright = Quaternion.Euler(0f, rot.eulerAngles.y, 0f);
            var ground = Vector3.zero;
            var setDown = velocity.magnitude < SetDownSpeed && s.Tilt < SetDownTilt && SurfaceBelow(pos, out ground);
            try
            {
                var root = picker._droppedPotionsRoot;
                var before = p.transform.parent;
                picker.ReleaseFromCarry(p, fromApron);
                var t = p.transform;
                if (Settings.DebugInput)
                    Log.Msg($"belt: release {Name(p)}: parent {(before != null ? before.name : "-")} -> {(t.parent != null ? t.parent.name : "-")}, dropped root {(root != null ? Diagnostics.Path(root) : "-")}");
                t.SetParent(root, true); // like the game's drop: the dropped-bottles root, null in this build (scene root)
                t.SetPositionAndRotation(pos, rot);
                if (setDown)
                    // the game's own drop motion: the bottle floats from the hand to the spot and settles there
                    p.BeginFlyToDrop(root, ground, upright, false, new Il2CppSystem.Nullable<float>(), new Il2CppSystem.Nullable<Il2CppDG.Tweening.Ease>());
                else
                    p.Hurl(velocity, Random.insideUnitSphere * 2f);
                picker.RecordCarryRow(fromApron);
                picker._potionsPersistence?.RecordDropped(p);
            }
            catch (System.Exception e)
            {
                Log.Warn($"belt: putting down {Name(p)} failed: {e.Message}");
                return false;
            }
            Event($"{Hand(s)} {(setDown ? "set down" : "let go of")} {Name(p)} at {p.transform.position}{(fromApron ? " (apron)" : "")}");
            VRInput.Haptic(s.Right, 0.25f, 0.03f);
            _putDownCheck = (p, Time.unscaledTime + 4f);
            return true;
        }

        /// <summary>Setting down: a surface at most this far below the bottle (metres), hand slower than this, bottle tilted less.</summary>
        const float SetDownDrop = 0.3f, SetDownSpeed = 0.6f, SetDownTilt = 35f;
        static (PotionFacade p, float until) _putDownCheck;

        /// <summary>A walkable-ish surface under the bottle's pivot (other bottles don't count).</summary>
        static bool SurfaceBelow(Vector3 pivot, out Vector3 point)
        {
            point = default;
            var best = float.MaxValue;
            foreach (var hit in Physics.RaycastAll(pivot + Vector3.up * 0.05f, Vector3.down, SetDownDrop + 0.05f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.normal.y < 0.7f || hit.distance >= best || hit.collider.GetComponentInParent<PotionFacade>() != null)
                    continue;
                best = hit.distance;
                point = hit.point;
            }
            return best < float.MaxValue;
        }

        /// <summary>Once the let-go bottle rests (or after a few seconds): record where it ended up.</summary>
        static void CheckPutDown()
        {
            var p = _putDownCheck.p;
            if (p == null)
                return;
            if (p == null || p.IsViewModel)
            {
                _putDownCheck = default; // gone, or picked up again
                return;
            }
            if (!p.IsResting && Time.unscaledTime < _putDownCheck.until)
                return;
            _putDownCheck = default;
            var picker = VRRig.Hero != null ? VRRig.Hero._picker : null;
            picker?._potionsPersistence?.RecordDropped(p);
            Event($"{Name(p)} came to rest at {p.transform.position} ({p.CarryState.Value}, upright {Vector3.Angle(p.transform.up, Vector3.up):F0} deg off, under {(p.transform.parent != null ? p.transform.parent.name : "-")})");
        }

        static SlotFacade FreeSlotNear(Vector3 center)
        {
            SlotFacade best = null;
            var bestDist = float.MaxValue;
            foreach (var c in Physics.OverlapSphere(center, ShelveRadius, 1 << 10, QueryTriggerInteraction.Collide))
            {
                var slot = c != null ? c.GetComponentInParent<SlotFacade>() : null;
                if (slot == null || slot._potion != null)
                    continue;
                var dist = (slot.transform.position - center).sqrMagnitude;
                if (dist < bestDist)
                {
                    best = slot;
                    bestDist = dist;
                }
            }
            return best;
        }

        static void UpdateShelving()
        {
            if (_shelving == null)
                return;
            if (!_shelvePressed && AimTracker.Target == eAimTarget.PlaceableSlot)
            {
                _shelvePressed = true;
                Interact.Request();
            }
            if (IndexOf(_shelving) < 0)
            {
                var placed = _shelveSlot != null && _shelveSlot._potion == _shelving;
                Event($"shelved {Name(_shelving)}: {(placed ? "in the slot" : "left the hand")}");
                VRInput.Haptic(true, 0.4f, 0.05f);
                _shelving = null;
                ControllerAim.Override = false;
            }
            else if (Time.unscaledTime > _shelveUntil)
            {
                Event($"shelving {Name(_shelving)} refused (aim {AimTracker.Target} on {AimTracker.Focused}, pressed {_shelvePressed})");
                Buzz2(true);
                _shelving = null;
                ControllerAim.Override = false;
            }
        }

        static void AimAt(Vector3 target)
        {
            var eye = VRRig.Camera != null ? VRRig.Camera.transform.position : target - Vector3.forward;
            ControllerAim.SetOverride(eye, Quaternion.LookRotation((target - eye).normalized, Vector3.up));
        }

        // ---- selection and hand-to-hand pouring ----

        /// <summary>Make the game's selected bottle this one (lowering another raised bottle first).</summary>
        static void SelectFor(PotionFacade p)
        {
            var d = AimTracker.Data;
            var r = Resolver;
            var i = IndexOf(p);
            if (d == null || r == null || i < 0 || i >= _handCount)
                return;
            var raised = d.RaisedPotion.Value;
            if (raised != null && raised != p && r._raiser != null)
                r._raiser.Lower(true);
            if (d.SelectedIndex.Value != i && r._selector != null)
            {
                var before = d.SelectedIndex.Value;
                r._selector.Select(i, true);
                Event($"select {Name(p)}: index {before} -> {d.SelectedIndex.Value} (wanted {i}, can select {r._selector.CanSelect()})");
                // In the Raise pour mode selecting also raises; a bottle in the hand stays down until it is tilted
                // (a raised bottle would turn the next Interact on a shelved bottle into a pour).
                if (!_tiltWantsRaise && p != AimRaiseTarget())
                {
                    _keepDown = p;
                    _keepDownUntil = Time.unscaledTime + 0.5f;
                }
            }
        }

        static bool _tiltWantsRaise;
        static PotionFacade _keepDown;
        static float _keepDownUntil;

        /// <summary>The game raises a selected bottle a frame later (Raise mode): lower it unless a tilt wants it up.</summary>
        static void KeepDown(Il2CppCodeBase.Services.RuntimeDataService.PlayerRuntimeData d)
        {
            if (_keepDown == null)
                return;
            if (Time.unscaledTime > _keepDownUntil || _keepDown == AimRaiseTarget() || (Left.Potion == _keepDown && Left.Tilt > 45f) || (Right.Potion == _keepDown && Right.Tilt > 45f))
            {
                _keepDown = null;
                return;
            }
            var r = Resolver;
            if (d.RaisedPotion.Value == _keepDown && r != null && r._raiser != null)
            {
                r._raiser.Lower(true);
                Event($"kept {Name(_keepDown)} down after selecting it");
                _keepDown = null;
            }
        }

        static PotionFacade _aimRaised;
        static float _aimRaiseAt;
        static string _aimRaiseWait;

        /// <summary>
        /// The bottle to keep raised because its hand aims (setting RaiseWhileAiming): a hand-row bottle in the hand whose
        /// laser is the bright one. Raised, the game lights up the bottle in a slot at the laser as a pour target (the
        /// "Pour where it stands" skill) before any tilt, and that hand's trigger pours into it. Null while a tilt, a
        /// grab or a shelving is under way (those need the bottle down, or raise it themselves).
        /// </summary>
        static PotionFacade AimRaiseTarget() => AimRaiseTarget(ControllerAim.AimRight, false);

        static PotionFacade AimRaiseTarget(bool aimRight, bool ignoreTilt)
        {
            if (!Settings.RaiseWhileAiming || _shelving != null || ControllerAim.Override)
                return null;
            if (Left.Grabbing != null || Right.Grabbing != null)
                return null;
            if (!ignoreTilt && ((Left.Potion != null && Left.Tilt > 45f) || (Right.Potion != null && Right.Tilt > 45f)))
                return null;
            var s = SideOf(aimRight);
            if (s.Potion == null || !InHandRow(s.Potion))
                return null;
            return s.Potion;
        }

        /// <summary>A tilt of this bottle ended: does it stay raised because its hand aims (its trigger moved last)?</summary>
        public static bool StaysRaised(PotionFacade p) => Active && p != null && p == AimRaiseTarget(ControllerAim.TriggerAimRight, true);

        /// <summary>Raise the aiming hand's bottle, lower it again once that hand no longer aims with it.</summary>
        static void AimRaise(Il2CppCodeBase.Services.RuntimeDataService.PlayerRuntimeData d)
        {
            var raised = d.RaisedPotion.Value;
            if (_aimRaised != null && raised != _aimRaised)
                _aimRaised = null; // lowered by the game (a pour, the selection moved) or by a tilt
            if ((Left.Potion != null && Left.Tilt > 45f) || (Right.Potion != null && Right.Tilt > 45f))
                return; // the tilt owns raising and lowering
            var want = AimRaiseTarget();
            var r = Resolver;
            if (r == null || r._raiser == null)
                return;
            if (want == null)
            {
                if (_aimRaised != null && raised == _aimRaised)
                {
                    r._raiser.Lower(true);
                    Event($"lowered {Name(_aimRaised)}: its hand no longer aims");
                }
                _aimRaised = null;
                return;
            }
            if (raised == want)
            {
                _aimRaised = want;
                return;
            }
            if (AimTracker.PourMode != ePourMode.Raise)
            {
                // Direct pour mode (keyboard and mouse scheme): no raising, the selected bottle pours at a target as is.
                if (raised == null && d.SelectedIndex.Value != IndexOf(want))
                    SelectFor(want);
                return;
            }
            // Another bottle up that this did not raise (a pour in progress): leave it. Retry at most every 0.3 s.
            if (raised != null && raised != _aimRaised)
                return;
            if (Time.unscaledTime < _aimRaiseAt)
                return;
            var wait = !r.CanResolve() ? "the game cannot act now" : HeroHandSlotResolver.IsBusyAsSource(want) ? "it is busy" : null;
            if (wait != null)
            {
                if (_aimRaiseWait != wait)
                    Event($"raising {Name(want)} while its hand aims waits: {wait}");
                _aimRaiseWait = wait;
                return;
            }
            _aimRaiseWait = null;
            _aimRaiseAt = Time.unscaledTime + 0.3f;
            _tiltWantsRaise = true;
            SelectFor(want);
            _tiltWantsRaise = false;
            if (d.RaisedPotion.Value != want)
                r._raiser.Raise(want, true);
            _aimRaised = d.RaisedPotion.Value == want ? want : null;
            Event($"raised {Name(want)} while its hand aims: {(_aimRaised != null ? "ok" : "not yet")}");
        }

        /// <summary>Lower the raised bottle (the tilt ended).</summary>
        public static void Lower()
        {
            var r = Resolver;
            var d = AimTracker.Data;
            if (r != null && r._raiser != null && d != null && d.RaisedPotion.Value != null)
            {
                r._raiser.Lower(true);
                Event("lowered after the tilt");
            }
        }

        /// <summary>The selected bottle follows the hands: the tilting one, else the last one taken.</summary>
        static void KeepSelection(Il2CppCodeBase.Services.RuntimeDataService.PlayerRuntimeData d)
        {
            if (_shelving != null)
                return;
            Side s = null;
            if (Left.Potion != null && Left.Tilt > 45f) s = Left;
            if (Right.Potion != null && Right.Tilt > 45f && (s == null || Right.Tilt > s.Tilt)) s = Right;
            if (s == null)
                return;
            // Raised already: the tilting bottle (a tilt or the aim raised it), or another one the game is pouring from.
            var raised = d.RaisedPotion.Value;
            if (raised != null && (raised == s.Potion || raised != _aimRaised))
                return;
            _tiltWantsRaise = true;
            SelectFor(s.Potion);
            _tiltWantsRaise = false;
        }

        /// <summary>Called by the tilt gesture once the source is raised and tilted over the other hand's bottle.</summary>
        public static void PourIntoOtherHand(PotionFacade src, PotionFacade dst, bool srcRight)
        {
            var r = Resolver;
            var j = IndexOf(dst);
            if (r == null || j < 0 || IndexOf(src) < 0)
                return;
            if (!InHandRow(src) || !InHandRow(dst))
            {
                PourDirect(r, src, dst, srcRight);
                return;
            }
            if (!r.CanResolve())
            {
                Event($"pour {Name(src)} into {Name(dst)}: the game is busy (pouring or not playing)");
                return;
            }
            _pourCheck = (src, dst, dst.Contents != null ? dst.Contents.Count : -1, Time.unscaledTime + 1.5f, srcRight);
            _pourDone = false;
            Event($"pour {Name(src)} {Liquid(src)} into {Name(dst)} {Liquid(dst)}");
            r.HandSlot_Performed(j);
        }

        /// <summary>Is this carried bottle in the hand row (not the apron)?</summary>
        public static bool InHandRow(PotionFacade p)
        {
            var i = IndexOf(p);
            return i >= 0 && i < _handCount;
        }

        /// <summary>
        /// A pour where a bottle comes from the apron (the game's hand-slot pour only knows the hand row): the game's
        /// own bottle-to-bottle pour, which checks the essence and room the same way.
        /// </summary>
        static void PourDirect(HeroHandSlotResolver r, PotionFacade src, PotionFacade dst, bool srcRight)
        {
            var pourer = r._pourer;
            if (pourer == null)
                return;
            _pourCheck = (src, dst, dst.Contents != null ? dst.Contents.Count : -1, Time.unscaledTime + 1.5f, srcRight);
            _pourDone = false;
            bool ok;
            try { ok = pourer.TryPour(src, dst); }
            catch (System.Exception e)
            {
                Log.Warn($"belt: pouring {Name(src)} into {Name(dst)} failed: {e.Message}");
                ok = false;
            }
            Event($"pour {Name(src)} {Liquid(src)} into {Name(dst)} {Liquid(dst)} (apron, direct): {(ok ? "started" : "refused")}");
        }

        /// <summary>Direct pour mode: raise the source with the game's hand slot action (select + raise).</summary>
        public static void RaiseForPour(PotionFacade src)
        {
            var r = Resolver;
            var i = IndexOf(src);
            if (r == null || i < 0 || i >= _handCount || !r.CanResolve())
                return;
            r.HandSlot_Performed(i);
        }

        static void CheckPour()
        {
            if (_pourCheck.src == null || _pourDone || Time.unscaledTime < _pourCheck.at)
                return;
            _pourDone = true;
            var dst = _pourCheck.dst;
            var after = dst != null && dst.Contents != null ? dst.Contents.Count : -1;
            var poured = after != _pourCheck.before;
            Event($"poured {(poured ? "ok" : "REFUSED")}: {Name(_pourCheck.src)} {Liquid(_pourCheck.src)}, {Name(dst)} {Liquid(dst)}");
            if (poured)
            {
                VRInput.Haptic(true, 0.5f, 0.08f);
                VRInput.Haptic(false, 0.5f, 0.08f);
            }
            else
                Buzz2(_pourCheck.right);
            _pourCheck = default;
        }

        static string Liquid(PotionFacade p) => p != null && p.Contents != null ? $"{p.Contents.Count}/{p.Contents.Capacity}" : "?";

        // ---- rendering ----

        struct Saved { public Transform T; public Vector3 Pos, Scale; public Quaternion Rot; }
        static readonly List<Saved> _saved = new();
        static bool _restoreQueued;
        static readonly WaitForEndOfFrame EndOfFrame = new();

        /// <summary>Right before rendering: hang the bottles on the belt and put the held ones into the hands.</summary>
        public static void BeforeRender()
        {
            Restore();
            if (!Active || Potions.Count == 0 || !HandView.Resolve())
                return;
            var scale = WorldScale();
            var beltRot = VRRig.TrackingToWorldRotation * Quaternion.Euler(0f, Body.Value, 0f);
            for (var i = 0; i < Potions.Count && i < Slots.Count; i++)
            {
                var p = Potions[i];
                if (p == null)
                    continue;
                Vector3 pos;
                Quaternion rot;
                if (p == Left.Potion || p == Right.Potion)
                {
                    var h = p == Left.Potion ? VRInput.Left : VRInput.Right;
                    HeldPose(h, out pos, out rot);
                }
                else
                {
                    pos = VRRig.TrackingToWorld(ToU(Slots[i]));
                    rot = beltRot;
                }
                var t = p.transform;
                _saved.Add(new Saved { T = t, Pos = t.localPosition, Rot = t.localRotation, Scale = t.localScale });
                t.SetPositionAndRotation(pos, rot);
                var lossy = t.lossyScale.x;
                if (lossy > 1e-5f && scale > 0f)
                    t.localScale *= scale * BottleScale / lossy;
            }
            if (!_restoreQueued)
            {
                _restoreQueued = true;
                MelonCoroutines.Start(RestoreAtEndOfFrame());
            }
        }

        static IEnumerator RestoreAtEndOfFrame()
        {
            yield return EndOfFrame;
            _restoreQueued = false;
            Restore();
        }

        static void Restore()
        {
            for (var i = _saved.Count - 1; i >= 0; i--)
            {
                var s = _saved[i];
                if (s.T == null)
                    continue;
                s.T.localPosition = s.Pos;
                s.T.localRotation = s.Rot;
                s.T.localScale = s.Scale;
            }
            _saved.Clear();
        }

        /// <summary>The scale of a bottle standing in the world (shelves, pile), measured once per scene.</summary>
        static float WorldScale()
        {
            if (_worldScale > 0f)
                return _worldScale;
            var hero = VRRig.Hero;
            foreach (var p in Object.FindObjectsByType<PotionFacade>(FindObjectsSortMode.None))
            {
                if (hero != null && p.transform.IsChildOf(hero.transform))
                    continue;
                _worldScale = p.transform.lossyScale.x;
                Log.Msg($"belt: world bottle scale {_worldScale:F3} ({p.name})");
                break;
            }
            return _worldScale;
        }

        public static void Forget()
        {
            Restore();
            Reset();
            HandHighlight.Forget();
            _worldScale = -1f;
            _resolver = null;
            _candidates.Clear();
            _candidatesAt = -1f;
            _mouths.Clear();
        }

        // ---- helpers ----

        static void Buzz2(bool right)
        {
            VRInput.Haptic(right, 0.6f, 0.04f);
            MelonCoroutines.Start(Later(0.1f, () => VRInput.Haptic(right, 0.6f, 0.04f)));
        }

        static IEnumerator Later(float seconds, System.Action a)
        {
            var until = Time.unscaledTime + seconds;
            while (Time.unscaledTime < until)
                yield return null;
            a();
        }

        static string Hand(Side s) => s.Right ? "right hand" : "left hand";

        static void Event(string e)
        {
            LastEvent = e;
            Log.Msg("belt: " + e);
        }

        static NVec ToN(Vector3 v) => new(v.x, v.y, v.z);
        static Vector3 ToU(NVec v) => new(v.X, v.Y, v.Z);
    }
}
