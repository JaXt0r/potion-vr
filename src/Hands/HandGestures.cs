using Il2Cpp;
using Il2CppCodeBase.Components.Potions;
using PotionVR.Input;
using PotionVR.Rig;
using UnityEngine;

namespace PotionVR.Hands
{
    /// <summary>
    /// Off-hand gestures on top of the button mapping: tilt the bottles to pour (PotionConfirm presses, see
    /// <see cref="TiltPour"/>), and throw the selected bottle by opening the off-hand grip during a fast swing (the
    /// game's Drop, then the dropped potion is hurled with the hand's velocity). Also the haptic feedback.
    /// </summary>
    internal static class HandGestures
    {
        static readonly TiltPour Tilt = new();

        /// <summary>Settings (re)loaded: tilt angles and throw speed.</summary>
        public static void ApplySettings()
        {
            Tilt.EnterDegrees = Settings.TiltPourDegrees;
            Tilt.ExitDegrees = System.Math.Min(Settings.TiltStopDegrees, Settings.TiltPourDegrees - 5f);
            Flick.MinSpeed = Settings.ThrowSpeed;
        }
        static readonly FlickThrow Flick = new();
        static readonly ButtonPulse Confirm = new();
        static readonly ButtonPulse Drop = new();
        static readonly ButtonPulse Interact = new();

        static Vector3 _lastPos, _velocity;
        static bool _hasLast;
        static PotionFacade _throwing;
        static Vector3 _throwVelocity;
        static float _throwUntil;

        /// <summary>For tests and diagnostics.</summary>
        public static float TiltDegrees { get; private set; }
        public static Vector3 Velocity => _velocity;
        public static string LastThrow = "-";
        /// <summary>Log gesture presses (tests).</summary>
        public static bool Debug;

        static HandState Off => Settings.Mapper.LeftHanded ? VRInput.Right : VRInput.Left;
        static bool MainIsRight => !Settings.Mapper.LeftHanded;

        static bool _hooked;

        static void Hook()
        {
            if (_hooked)
                return;
            _hooked = true;
            AimTracker.Changed += () =>
            {
                if (AimTracker.Target != eAimTarget.None && AimTracker.Target != eAimTarget.DropSurface)
                    VRInput.Haptic(ControllerAim.AimRight, 0.15f, 0.02f);
            };
            AimTracker.HeldChanged += (before, after) =>
            {
                VRInput.Haptic(!MainIsRight, 0.4f, 0.05f);
                if (after < before)
                    OnBottleLeftHand();
            };
        }

        /// <summary>Per frame, before the gamepad is sent: adds gesture presses to the pad.</summary>
        public static void Apply(ref PadOut pad, float dt)
        {
            Hook();
            var off = Off;
            var active = VRRig.DrivesHero && GameState.InGameplay && off.Tracked;
            UpdateVelocity(off, active, dt);

            if (active && PotionBelt.Active)
                BeltTilt(dt);
            else if (active)
            {
                // Tilt: angle between the bottles' up (the grip's up, see HandView) and world up.
                TiltDegrees = Vector3.Angle(off.Rotation * Vector3.up, Vector3.up);
                var raised = AimTracker.Data != null && AimTracker.Data.RaisedPotion.Value != null;
                Press(Tilt.Update(TiltDegrees, AimTracker.PourMode == ePourMode.Raise, raised, IsPourTarget(), dt), raised);

                if (Flick.Update(off.Grip, _velocity.magnitude, dt))
                    StartThrow();
            }
            else
            {
                Flick.Update(0f, 0f, dt);
                ControllerAim.AimHandRight = null;
            }

            if (Confirm.Tick())
                pad.RightTrigger = 1f;
            if (Drop.Tick())
                pad.Buttons |= PadButton.East;
            if (Interact.Tick())
                pad.Buttons |= PadButton.West;
            if (pad.Turn != 0f)
            {
                VRInput.Haptic(true, 0.1f, 0.02f);
                VRInput.Haptic(false, 0.1f, 0.02f);
            }

            if (_throwing != null && Time.unscaledTime > _throwUntil)
                _throwing = null; // the drop did not happen (nothing selected, no room)
        }

        static void Press(TiltPress press, bool raised)
        {
            if (press == TiltPress.Confirm)
                Confirm.Request();
            else if (press == TiltPress.Interact)
                Interact.Request();
            if (press != TiltPress.None && Debug)
                Log.Msg($"tilt: {press} (tilt {TiltDegrees:F0}, mode {AimTracker.PourMode}, raised {raised}, aim {AimTracker.Target})");
        }

        static bool _handPoured, _tiltRaised;
        static PotionFacade _tiltPotion;

        /// <summary>
        /// Belt mode: the hand holding a bottle tilts it. Over the other hand's bottle it pours into that one (the game's
        /// hand-slot pour, once the source is raised); otherwise the usual tilt pour, aimed from the tilting hand.
        /// </summary>
        static void BeltTilt(float dt)
        {
            Flick.Update(0f, 0f, dt); // belt throws happen on release (PotionBelt)
            if (!PotionBelt.TryGetTilting(out var right, out var tilt, out var potion, out var over))
            {
                TiltDegrees = 0f;
                Tilt.Update(0f, false, false, false, dt);
                ControllerAim.AimHandRight = null;
                _handPoured = false;
                return;
            }
            TiltDegrees = tilt;
            ControllerAim.AimHandRight = tilt >= 45f ? right : null;
            var d = AimTracker.Data;
            var raisedPotion = d != null ? d.RaisedPotion.Value : null;
            var raised = raisedPotion != null;
            var raiseMode = AimTracker.PourMode == ePourMode.Raise;
            var press = Tilt.Update(tilt, raiseMode, raised, IsPourTarget() && over == null, dt);
            if (press == TiltPress.Confirm && !Tilt.Tilted)
                press = TiltPress.None; // straightening: lowered directly below (a press would toggle it back up)
            Press(press, raised);

            if (Tilt.Tilted)
                _tiltPotion = potion;
            else if (_tiltPotion != null)
            {
                // Straightened: a bottle this tilt raised (or poured from) goes down again, so Interact grabs again.
                // A bottle in the aiming hand stays up (RaiseWhileAiming): the next pour target lights up again.
                if (raisedPotion != null && raisedPotion == _tiltPotion && (_handPoured || _tiltRaised) && !PotionBelt.StaysRaised(_tiltPotion))
                    PotionBelt.Lower();
                _tiltPotion = null;
                _tiltRaised = false;
            }
            if (Tilt.Tilted && raisedPotion == potion)
                _tiltRaised = true;
            if (!Tilt.Tilted)
                _handPoured = false;
            else if (over != null && !_handPoured)
            {
                if (!PotionBelt.InHandRow(potion) || !PotionBelt.InHandRow(over))
                {
                    // An apron bottle: the game cannot raise it, so pour straight away (the game's bottle-to-bottle pour).
                    _handPoured = true;
                    PotionBelt.PourIntoOtherHand(potion, over, right);
                }
                else if (raisedPotion == potion)
                {
                    _handPoured = true;
                    PotionBelt.PourIntoOtherHand(potion, over, right);
                }
                else if (!raised && !raiseMode)
                    PotionBelt.RaiseForPour(potion); // Direct mode: the tilt does not raise
            }
        }

        /// <summary>Throw this held bottle with this velocity (belt release): the game's Drop, then a hurl.</summary>
        public static void Throw(PotionFacade potion, Vector3 velocity)
        {
            _throwing = potion;
            _throwVelocity = velocity;
            _throwUntil = Time.unscaledTime + 0.5f;
            Drop.Request();
        }

        /// <summary>Interact now pours: the aim is on a pour target (a shelved bottle counts only while raised).</summary>
        static bool IsPourTarget() =>
            AimTracker.Target is eAimTarget.PourableVat or eAimTarget.PourableShelvedPotion or eAimTarget.PourableHolder;

        static void UpdateVelocity(in HandState off, bool active, float dt)
        {
            if (!active || dt <= 0f)
            {
                _hasLast = false;
                _velocity = Vector3.zero;
                return;
            }
            var pos = VRRig.TrackingToWorld(off.Position);
            if (_hasLast)
                _velocity = Vector3.Lerp(_velocity, (pos - _lastPos) / dt, 0.6f);
            _lastPos = pos;
            _hasLast = true;
        }

        static void StartThrow()
        {
            var d = AimTracker.Data;
            if (d == null || d.HeldPotions.Count == 0)
                return;
            var index = Mathf.Clamp(d.SelectedIndex.Value, 0, d.HeldPotions.Count - 1);
            _throwing = d.HeldPotions._innerList[index];
            _throwVelocity = _velocity;
            _throwUntil = Time.unscaledTime + 0.5f;
            Drop.Request();
            Log.Msg($"throw: {(_throwing != null ? _throwing.name : "-")} at {_throwVelocity.magnitude:F1} m/s");
        }

        /// <summary>A bottle left the hand: if it is the one being thrown, give it the hand's velocity.</summary>
        static void OnBottleLeftHand()
        {
            var potion = _throwing;
            _throwing = null;
            if (potion == null || potion == null)
                return;
            var d = AimTracker.Data;
            for (var i = 0; d != null && i < d.HeldPotions.Count; i++)
                if (d.HeldPotions._innerList[i] == potion)
                    return; // a different bottle left
            var spin = Random.insideUnitSphere * 6f;
            potion.Hurl(_throwVelocity, spin);
            LastThrow = $"{potion.name} v={_throwVelocity}";
            Log.Msg($"throw: hurled {potion.name} with {_throwVelocity}");
        }
    }
}
