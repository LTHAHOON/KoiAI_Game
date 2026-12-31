using Cysharp.Threading.Tasks;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using KoiAI.Core;
using KoiAI.Item;
using KoiAI.Nav;
using KoiAI.Player;
using R3;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace KoiAI.AI
{
    public enum BossAttackMode
    {
        MeleeScythe,
        RangedSpellcast
    }

    public sealed class FinalBossCombat : MonoBehaviour
    {
        internal sealed class CompanionHazard
        {
            internal Vector3 Start;
            internal Vector3 End;
            internal Vector3 Source;
            internal Vector3 Forward;
            internal float Radius;
            internal float Speed;
            internal float ImpactAt;
            internal double? LastTravelSampleAt;
            internal bool IsActive = true;

            internal Vector3 GetLookAheadEnd(float seconds)
            {
                return Speed > 0f ? Vector3.MoveTowards(Start, End, Speed * seconds) : End;
            }
        }

        private readonly List<CompanionHazard> _companionHazards = new();
        private readonly Collider[] _companionHazardHits = new Collider[32];
        private double _volleyRenderTime;
        private float _volleyRenderDelta;
        private int _volleyRenderFrame = -1;

        private readonly struct VolleyForecast
        {
            internal readonly float FlightEnd;
            internal readonly float End;
            internal readonly float FlightStart;
            internal readonly float PendingTravel;
            internal readonly float PendingPhysicsEnd;
            internal readonly bool HasPendingSweep;
            internal readonly bool HasFutureSweep;
            internal readonly float RenderPadding;
            internal readonly float PhysicsStep;

            internal VolleyForecast(float flightStart, float travelTime, float pendingTravel,
                float pendingPhysicsEnd, bool hasPendingSweep, float renderPadding, float physicsStep)
            {
                FlightStart = flightStart;
                FlightEnd = flightStart + travelTime;
                PendingTravel = pendingTravel;
                PendingPhysicsEnd = pendingPhysicsEnd;
                HasPendingSweep = hasPendingSweep;
                HasFutureSweep = !hasPendingSweep || pendingTravel < travelTime;
                RenderPadding = renderPadding;
                PhysicsStep = physicsStep;
                End = Mathf.Max(physicsStep, HasFutureSweep ? FlightEnd + renderPadding : PendingPhysicsEnd);
            }
        }

        private VolleyForecast GetVolleyForecast(CompanionHazard hazard, float physicsStep)
        {
            bool inFixed = Time.inFixedTimeStep;
            bool hasFrameTiming = _volleyRenderFrame == Time.frameCount;
            double fixedTime = Time.fixedTimeAsDouble;
            double bodyTime = fixedTime - (inFixed ? physicsStep : 0f);
            double renderTime = !inFixed ? Time.timeAsDouble : hasFrameTiming ? _volleyRenderTime : fixedTime;
            float renderDelta = !inFixed ? Time.deltaTime : hasFrameTiming ? _volleyRenderDelta : Time.maximumDeltaTime;
            float travelTime = Vector3.Distance(hazard.Start, hazard.End) / hazard.Speed;
            bool hasPendingSweep = hazard.LastTravelSampleAt is double sampledAt && sampledAt < renderTime;
            float pendingTravel = hasPendingSweep ? Mathf.Min(travelTime, renderDelta) : 0f;
            double flightStart = hazard.LastTravelSampleAt.HasValue
                ? renderTime - pendingTravel
                : System.Math.Max(hazard.ImpactAt, renderTime);

            // The shot segment is fixed for the render batch. Only the remaining body commands change.
            float pendingPhysicsEnd = inFixed && hasPendingSweep
                ? (1 + Mathf.Max(0, Mathf.FloorToInt((float)((renderTime - fixedTime) / physicsStep) + 0.0001f))) * physicsStep
                : 0f;
            return new VolleyForecast((float)(flightStart - bodyTime), travelTime, pendingTravel,
                pendingPhysicsEnd, hasPendingSweep, Mathf.Max(physicsStep, renderDelta), physicsStep);
        }

        internal CompanionHazard FindCompanionHazard(Health.Health health, float leadTime)
        {
            if (!health || !_characters || !_characters.TryGetBossTarget(health, out _))
                return null;

            foreach (CompanionHazard hazard in _companionHazards)
            {
                if (!hazard.IsActive || hazard.ImpactAt > Time.time + leadTime)
                    continue;

                float travelLead = leadTime - Mathf.Max(0f, hazard.ImpactAt - Time.time);
                Vector3 end = hazard.GetLookAheadEnd(travelLead);
                int count = Physics.OverlapCapsuleNonAlloc(hazard.Start, end, hazard.Radius,
                    _companionHazardHits, _characters.BossTargetLayers, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                {
                    Collider hit = _companionHazardHits[i];
                    if (hit.GetComponentInParent<Health.Health>() != health)
                        continue;

                    Vector3 from = hazard.Forward.sqrMagnitude > 0f
                        ? hazard.Source + Vector3.up * 1.8f
                        : hazard.Start;
                    Vector3 toward = hit.bounds.center - from;
                    if (hazard.Forward.sqrMagnitude > 0f)
                    {
                        Vector3 flat = Vector3.ProjectOnPlane(toward, Vector3.up);
                        if (Mathf.Abs(GetTargetFloorPosition(health.transform).y - hazard.Source.y) > _arenaMaxHeightDiff ||
                            (flat.sqrMagnitude > 0.0001f && Vector3.Dot(flat.normalized, hazard.Forward) < _scytheArcMinDot))
                            continue;
                    }
                    if (!Physics.Raycast(from, toward.normalized, toward.magnitude, _obstacles, QueryTriggerInteraction.Ignore))
                        return hazard;
                }
            }
            return null;
        }

        internal CompanionHazard FindCompanionDestinationHazard(Health.Health health, Vector3 offset, float leadTime)
        {
            if (!health || !_characters || !_characters.TryGetBossTarget(health, out _) ||
                !health.TryGetComponent(out Collider body) || !body.enabled)
                return null;

            foreach (CompanionHazard hazard in _companionHazards)
            {
                if (!hazard.IsActive || hazard.ImpactAt > Time.time + leadTime)
                    continue;

                if (CanHitCompanionAtOffset(hazard, health.transform, body.bounds, offset))
                    return hazard;
            }
            return null;
        }

        internal CompanionHazard GetActiveCompanionHazard()
        {
            foreach (CompanionHazard hazard in _companionHazards)
            {
                if (hazard.IsActive)
                    return hazard;
            }
            return null;
        }

        internal CompanionHazard FindCompanionRouteHazard(Health.Health health, Vector3 floor,
            Vector3[] corners, int firstCorner, int count, float distance, float speed, NavigationController.DodgeMotion motion,
            bool hasSteering, float acceleration, float stoppingDistance, bool autoBraking, bool steeringCoversFlight)
        {
            if (!health || !_characters || !_characters.TryGetBossTarget(health, out _) ||
                !health.TryGetComponent(out Collider body) || !body.enabled || speed <= 0f)
                return null;

            Bounds bounds = body.bounds;
            float now = Time.time;
            Vector3 firstLeg = corners[firstCorner] - floor;
            Vector3 pathAxis = Vector3.ProjectOnPlane(firstLeg, Vector3.up).normalized;
            foreach (CompanionHazard hazard in _companionHazards)
            {
                if (!hazard.IsActive)
                    continue;

                float launchTime = Mathf.Max(0f, hazard.ImpactAt - now);
                if (hazard.Speed > 0f)
                {
                    Bounds arrivalBody = bounds;
                    arrivalBody.center += corners[count - 1] - floor;
                    // The body can stop short of the path endpoint anywhere inside the arrival tolerance.
                    VolleyForecast forecast = GetVolleyForecast(hazard, motion.StepTime);
                    if (OverlapsCompanionArrival(arrivalBody, hazard, stoppingDistance) ||
                        (!steeringCoversFlight &&
                         (VolleyCrossesCompanionSteering(hazard, bounds, forecast, motion,
                            hasSteering, pathAxis, firstLeg.magnitude) ||
                          VolleyCrossesCompanionRoute(hazard, bounds, floor, corners, firstCorner, count, distance,
                            forecast, speed, motion,
                            acceleration, stoppingDistance, autoBraking))))
                        return hazard;
                    continue;
                }

                Vector3 previous = floor;
                float departure = 0f;
                for (int i = firstCorner; i < count && departure <= launchTime; i++)
                {
                    Vector3 next = corners[i];
                    float duration = Vector3.Distance(previous, next) / speed;
                    float arrival = departure + duration;
                    if (duration > 0.0001f && launchTime <= arrival)
                    {
                        Vector3 offset = Vector3.Lerp(previous, next, (launchTime - departure) / duration) - floor;
                        if (CanHitCompanionAtOffset(hazard, health.transform, bounds, offset))
                            return hazard;
                    }
                    previous = next;
                    departure = arrival;
                }
            }
            return null;
        }

        internal bool TryGetSafeCompanionSteering(Health.Health health, NavigationController.DodgeMotion motion,
            out int steps, out CompanionHazard steeringHazard)
        {
            steps = 0;
            steeringHazard = null;
            if (!health || !health.TryGetComponent(out Collider body) || !body.enabled)
                return false;

            float duration = 0f;
            foreach (CompanionHazard hazard in _companionHazards)
            {
                if (!hazard.IsActive)
                    continue;
                if (hazard.Speed <= 0f)
                {
                    steeringHazard = hazard;
                    return false;
                }

                VolleyForecast forecast = GetVolleyForecast(hazard, motion.StepTime);
                // Use live steering only for an imminent shot, checking the entire remaining flight.
                if (forecast.FlightEnd > 0.35f ||
                    VolleyOverlapsDodgeMotion(hazard, body.bounds, forecast, forecast.End, motion))
                {
                    steeringHazard = hazard;
                    return false;
                }

                if (forecast.End > duration)
                {
                    duration = forecast.End;
                    steeringHazard = hazard;
                }
            }

            // Keep the same whole-step deadline when subtracting successive fixed timestamps.
            steps = Mathf.CeilToInt(duration / motion.StepTime - 0.0001f);
            return steps > 0;
        }

        private static bool VolleyCrossesCompanionSteering(CompanionHazard hazard, Bounds body, VolleyForecast forecast,
            NavigationController.DodgeMotion motion, bool hasSteering,
            Vector3 pathAxis, float firstLegDistance)
        {
            // Local avoidance can change on the next agent update. Only extrapolate near-term motion
            // and stop using this steering sample at the next route corner.
            float duration = motion.StepTime;
            if (hasSteering)
            {
                duration = Mathf.Max(duration, 0.20f);
                float progress = Vector3.Dot(motion.Velocity, pathAxis);
                if (progress > 0.001f)
                    duration = Mathf.Max(motion.StepTime, Mathf.Min(duration, firstLegDistance / progress));
            }
            return VolleyOverlapsDodgeMotion(hazard, body, forecast, Mathf.Min(forecast.End, duration), motion);
        }

        private static bool VolleyOverlapsDodgeMotion(CompanionHazard hazard, Bounds body, VolleyForecast forecast,
            float duration, NavigationController.DodgeMotion motion)
        {
            float verticalVelocity = motion.Velocity.y;
            Vector3 offset = Vector3.zero;
            int steps = Mathf.CeilToInt(duration / motion.StepTime - 0.0001f);
            for (int step = 0; step < steps; step++)
            {
                float start = step * motion.StepTime;
                float end = (step + 1) * motion.StepTime;
                Vector3 next = offset + motion.GetStep(ref verticalVelocity);
                if (VolleyOverlapsMovingBody(hazard, body, forecast, start, end, offset, next))
                    return true;
                offset = next;
            }
            return false;
        }

        private static bool VolleyCrossesCompanionRoute(CompanionHazard hazard, Bounds body, Vector3 floor,
            Vector3[] corners, int corner, int count, float distance, VolleyForecast forecast,
            float speed, NavigationController.DodgeMotion motion,
            float acceleration, float stoppingDistance, bool autoBraking)
        {
            float time = motion.StepTime;
            Vector3 firstLeg = corners[corner] - floor;
            float verticalVelocity = motion.Velocity.y;
            Vector3 firstStep = motion.GetStep(ref verticalVelocity);
            Vector3 position = floor + firstStep;
            Vector3 nextLeg = corners[corner] - position;
            float currentSpeed = Mathf.Clamp(Vector3.Dot(firstStep / time,
                Vector3.ProjectOnPlane(nextLeg, Vector3.up).normalized), 0f, speed);
            float remaining = Mathf.Max(0f, distance - firstLeg.magnitude + nextLeg.magnitude - stoppingDistance);
            while (time < forecast.End && remaining > 0.001f && corner < count)
            {
                Vector3 toCorner = corners[corner] - position;
                float length = toCorner.magnitude;
                if (length <= 0.001f)
                {
                    corner++;
                    continue;
                }

                float step = motion.StepTime;
                float targetSpeed = autoBraking ? Mathf.Min(speed, Mathf.Sqrt(2f * acceleration * remaining)) : speed;
                float nextSpeed = Mathf.MoveTowards(currentSpeed, targetSpeed, acceleration * step);
                float travelSpeed = (currentSpeed + nextSpeed) * 0.5f;
                if (travelSpeed <= 0.001f)
                    break;

                float travel = Mathf.Min(travelSpeed * step, Mathf.Min(length, remaining));
                float nextTime = time + travel / travelSpeed;
                Vector3 next = position + toCorner * (travel / length);
                if (VolleyOverlapsMovingBody(hazard, body, forecast, time, nextTime, position - floor, next - floor))
                    return true;

                currentSpeed = Mathf.MoveTowards(currentSpeed, nextSpeed, acceleration * (nextTime - time));
                position = next;
                time = nextTime;
                remaining -= travel;
            }

            Vector3 stopOffset = position - floor;
            return time < forecast.End && VolleyOverlapsMovingBody(hazard, body, forecast,
                time, forecast.End, stopOffset, stopOffset);
        }

        private static bool VolleyOverlapsMovingBody(CompanionHazard hazard, Bounds body, VolleyForecast forecast,
            float from, float to, Vector3 fromOffset, Vector3 toOffset)
        {
            if (to <= from)
                return false;

            float pendingEnd = forecast.PendingPhysicsEnd;
            if (forecast.HasPendingSweep && (from == 0f || from < pendingEnd))
            {
                Vector3 endOffset = Vector3.Lerp(fromOffset, toOffset, Mathf.Clamp01((pendingEnd - from) / (to - from)));
                if (VolleyOverlapsBodyStep(body, hazard.Radius, hazard.Start,
                        hazard.GetLookAheadEnd(forecast.PendingTravel), fromOffset, endOffset))
                    return true;
            }

            // For later frames, allow a window around the predicted flight instead of replaying
            // the current render delta as a fixed cadence. Each command checks the next real sweep again.
            float futureFrom = Mathf.Max(from, pendingEnd);
            float futureEnd = to + forecast.PhysicsStep - forecast.FlightStart;
            if (!forecast.HasFutureSweep || to <= futureFrom || futureEnd < forecast.PendingTravel)
                return false;

            float futureStart = Mathf.Max(forecast.PendingTravel,
                futureFrom - forecast.RenderPadding - forecast.FlightStart);
            Vector3 futureOffset = Vector3.Lerp(fromOffset, toOffset, (futureFrom - from) / (to - from));
            return VolleyOverlapsBodyStep(body, hazard.Radius, hazard.GetLookAheadEnd(futureStart),
                hazard.GetLookAheadEnd(futureEnd), futureOffset, toOffset);
        }

        private static bool VolleyOverlapsBodyStep(Bounds body, float radius, Vector3 start, Vector3 end,
            Vector3 fromOffset, Vector3 toOffset)
        {
            // Enclose both the pre-command pose and every translated pose through the predicted step.
            Vector3 middle = (fromOffset + toOffset) * 0.5f;
            return OverlapsCompanionBody(body, radius + (toOffset - middle).magnitude, start - middle, end - middle);
        }

        private static bool OverlapsCompanionArrival(Bounds body, CompanionHazard hazard, float horizontalMargin)
        {
            if (!OverlapsCompanionBody(body, hazard.Radius + horizontalMargin, hazard.Start, hazard.End))
                return false;

            float bodyRadius = Mathf.Max(body.extents.x, body.extents.z);
            float halfSegment = Mathf.Max(0f, body.extents.y - bodyRadius);
            float radius = bodyRadius + hazard.Radius;
            Vector3 start = hazard.Start - body.center;
            Vector3 sweep = hazard.End - hazard.Start;

            float DistanceSquared(float t)
            {
                Vector3 point = start + sweep * t;
                float horizontal = Mathf.Max(0f, new Vector2(point.x, point.z).magnitude - horizontalMargin);
                float vertical = Mathf.Max(0f, Mathf.Abs(point.y) - halfSegment);
                return horizontal * horizontal + vertical * vertical;
            }

            // Distance to the body's vertical segment swept across the horizontal stopping disc is convex.
            // Minimize along the shot so a diagonal shot uses the same radius at every height.
            float low = 0f;
            float high = 1f;
            for (int i = 0; i < 24; i++)
            {
                float third = (high - low) / 3f;
                float left = low + third;
                float right = high - third;
                if (DistanceSquared(left) <= DistanceSquared(right))
                    high = right;
                else
                    low = left;
            }
            return DistanceSquared((low + high) * 0.5f) <= radius * radius;
        }

        private bool CanHitCompanionAtOffset(CompanionHazard hazard, Transform target, Bounds bounds, Vector3 offset)
        {
            bounds.center += offset;
            if (!OverlapsCompanionBody(bounds, hazard.Radius, hazard.Start, hazard.End))
                return false;
            if (hazard.Speed > 0f)
                return true;

            Vector3 from = hazard.Start;
            if (hazard.Forward.sqrMagnitude > 0f)
            {
                Vector3 toward = Vector3.ProjectOnPlane(bounds.center - hazard.Source, Vector3.up);
                if (Mathf.Abs(GetTargetFloorPosition(target).y + offset.y - hazard.Source.y) > _arenaMaxHeightDiff ||
                    (toward.sqrMagnitude > 0.0001f && Vector3.Dot(toward.normalized, hazard.Forward) < _scytheArcMinDot))
                    return false;
                from = hazard.Source + Vector3.up * 1.8f;
            }
            return !Physics.Linecast(from, bounds.center, _obstacles, QueryTriggerInteraction.Ignore);
        }

        private static bool OverlapsCompanionBody(Bounds bounds, float hazardRadius, Vector3 start, Vector3 end)
        {
            float bodyRadius = Mathf.Max(bounds.extents.x, bounds.extents.z);
            float bodyHalfSegment = Mathf.Max(0f, bounds.extents.y - bodyRadius);
            Vector3 bottom = bounds.center - Vector3.up * bodyHalfSegment;
            Vector3 top = bounds.center + Vector3.up * bodyHalfSegment;
            Vector3 sweep = end - start;
            Vector3 flatSweep = Vector3.ProjectOnPlane(sweep, Vector3.up);
            Vector3 flatToCenter = Vector3.ProjectOnPlane(bounds.center - start, Vector3.up);
            float t = Mathf.Clamp01(Vector3.Dot(flatToCenter, flatSweep) / Mathf.Max(0.0001f, flatSweep.sqrMagnitude));
            Vector3 point = start + t * sweep;
            Vector3 bodyPoint = new(bounds.center.x, Mathf.Clamp(point.y, bottom.y, top.y), bounds.center.z);
            float distance = Mathf.Min((point - bodyPoint).sqrMagnitude,
                Mathf.Min(DistanceToSweepSquared(bottom, start, sweep), DistanceToSweepSquared(top, start, sweep)));
            float radius = hazardRadius + bodyRadius;
            return distance <= radius * radius;
        }

        private static float DistanceToSweepSquared(Vector3 point, Vector3 start, Vector3 sweep)
        {
            float t = Mathf.Clamp01(Vector3.Dot(point - start, sweep) / Mathf.Max(0.0001f, sweep.sqrMagnitude));
            return (point - (start + t * sweep)).sqrMagnitude;
        }

        private CompanionHazard TrackImpact(Vector3 point, float radius, float warning)
        {
            var hazard = new CompanionHazard
            {
                Start = point + Vector3.up * _scytheMinHeight,
                End = point + Vector3.up * _scytheMaxHeight,
                Source = point,
                Radius = radius,
                ImpactAt = Time.time + warning
            };
            _companionHazards.Add(hazard);
            return hazard;
        }

        private void EndCompanionHazard(CompanionHazard hazard)
        {
            if (hazard == null)
                return;
            hazard.IsActive = false;
            _companionHazards.Remove(hazard);
        }

        [SerializeField] private Health.Health _health;
        [SerializeField] private EntityIdentity _identity;
        [SerializeField] private Transform _visual;
        [SerializeField] private Collider _hurtbox;
        [SerializeField] private Animator _animator;
        [SerializeField] private Renderer[] _weaponRenderers;
        [SerializeField] private Renderer _enhancedWeapon;
        [SerializeField] private SkinnedMeshRenderer _afterimageSource;
        [SerializeField] private Material _afterimageMaterial;
        [SerializeField] private LineRenderer _warning;
        [SerializeField] private ParticleSystem _impact;
        [SerializeField] private Transform _spellCastSocket;
        [SerializeField] private Transform _scytheTipSocket;
        [SerializeField] private GameObject _energyBallPrefab;
        [SerializeField] private ParticleSystem _spellChargeVfx;
        [SerializeField] private ParticleSystem _scytheEnhanceVfx;
        [SerializeField] private WeaponData _sword;
        [SerializeField] private ProjectileData _bullet;
        [SerializeField] private ProjectileData _blade;
        [SerializeField] private LayerMask _obstacles;
        [SerializeField, Min(1)] private float _gunRange = 24;
        [SerializeField, Min(1)] private float _teleportRange = 20;
        [SerializeField, Min(10f)] private float _arenaRadius = 48f;
        [SerializeField, Min(1f)] private float _arenaMaxHeightDiff = 6.5f;
        [SerializeField, Min(0.5f)] private float _swordRange = 7.2f;
        [SerializeField, Min(1f)] private float _rangedMinDistance = 8.2f;
        [SerializeField, Min(1)] private float _shockwaveRange = 6;
        [SerializeField, Min(0)] private float _knockback = 7;
        [SerializeField, Min(0.25f)] private float _gunWarning = 0.65f;
        [SerializeField, Min(0.25f)] private float _swordWarning = 0.7f;
        [SerializeField, Min(0.25f)] private float _teleportWarning = 0.5f;
        [SerializeField, Min(0.5f)] private float _teleportCooldown = 2.2f;
        [SerializeField, Min(0.25f)] private float _shockwaveWarning = 1.4f;
        [SerializeField, Min(0.15f)] private float _shotInterval = 0.25f;
        [SerializeField, Min(0.25f)] private float _recovery = 0.7f;
        [SerializeField, Min(1f)] private float _chaseSpeed = 9.5f;
        [SerializeField, Min(60f)] private float _turnSpeed = 420f;
        [SerializeField, Range(0.1f, 0.9f)] private float _attack1HitNormalizedTime = 0.36f;
        [SerializeField, Range(0.15f, 0.95f)] private float _attack1HitEndNormalizedTime = 0.62f;
        [SerializeField, Range(0.1f, 0.9f)] private float _attack2HitNormalizedTime = 0.42f;
        [SerializeField, Range(0.15f, 0.95f)] private float _attack2HitEndNormalizedTime = 0.74f;
        [SerializeField, Range(-0.2f, 0.85f)] private float _scytheArcMinDot = 0.25f;
        [SerializeField, Min(0.1f)] private float _scytheMinHeight = 0.9f;
        [SerializeField, Min(1f)] private float _scytheMaxHeight = 4.2f;
        [SerializeField, Min(1)] private float _backstepDistance = 5.5f;
        [SerializeField, Min(0.15f)] private float _backstepTime = 0.4f;
        [SerializeField, Min(1)] private float _bulletSpeed = 20;
        [SerializeField, Min(1)] private float _bladeSpeed = 12;
        [SerializeField, Min(0.15f)] private float _energyBallScale = 1f;
        [SerializeField, Range(1, 6)] private int _gunShots = 3;
        [SerializeField, Range(1, 6)] private int _bladeCount = 1;
        [SerializeField, Range(1, 2)] private int _swordCombo = 2;
        [SerializeField, Range(2, 3)] private int _afterimageHops = 3;
        [SerializeField, Range(2, 6)] private int _sandevistanGhostCount = 4;
        [SerializeField, Min(0.1f)] private float _sandevistanMinLifetime = 0.22f;
        [SerializeField, Min(0.15f)] private float _sandevistanMaxLifetime = 0.36f;

        private static readonly int DitherAlpha = Shader.PropertyToID("_Dither_Alpha");
        private static readonly int AfterimageAlpha = Shader.PropertyToID("_Alpha");
        private static readonly int AfterimageBaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int AfterimageRimColor = Shader.PropertyToID("_RimColor");
        private static readonly int AfterimageBaseMap = Shader.PropertyToID("_BaseMap");
        private static readonly int LegacyMainTex = Shader.PropertyToID("_MainTex");
        private static readonly int BaseHitStateHash = Animator.StringToHash("Base Layer.Hit");
        private static readonly int HitLayerHitStateHash = Animator.StringToHash("Hit Layer.Hit");
        private static readonly int HitLayerEmptyStateHash = Animator.StringToHash("Hit Layer.Empty");
        private static readonly int BaseAttack1StateHash = Animator.StringToHash("Base Layer.Attack1");
        private static readonly int BaseAttack2StateHash = Animator.StringToHash("Base Layer.Attack2");
        private static readonly int BaseRoarStateHash = Animator.StringToHash("Base Layer.Roar");
        private static readonly int BaseDeathStateHash = Animator.StringToHash("Base Layer.Death");
        private const int RingSegments = 40;
        private const int GhostCount = 12;
        private readonly Ghost[] _ghosts = new Ghost[GhostCount];
        private readonly LineRenderer[] _shots = new LineRenderer[6];
        private readonly List<GameObject> _activeOrbs = new();
        private readonly Collider[] _hits = new Collider[24];
        private readonly List<AfterimageMaterialGroup> _afterimageGroups = new();
        private readonly List<Vector3> _combinedVertices = new();
        private readonly List<Vector3> _combinedNormals = new();
        private readonly List<Vector2> _combinedUvs = new();
        private readonly List<Vector3> _scratchVertices = new();
        private readonly List<Vector3> _scratchNormals = new();
        private readonly List<Vector2> _scratchUvs = new();
        private readonly List<int> _scratchTriangles = new();
        private List<int>[] _combinedSubmeshTriangles;
        private Material[] _afterimageGroupMaterials;
        private Mesh _bakeScratchMesh;
        private MaterialPropertyBlock _ghostProperties;
        private CharacterSwitchController _characters;
        private Coroutine _fight;
        private Vector3 _home;
        private int _nextGhost;
        private bool _phaseTwo;
        private int _generation;
        private int _meleeSwingIndex;
        private bool _lastTeleportArrived;
        private bool _lastTeleportWasDirectToTarget;
        private bool _usesSandevistanShader;
        private bool _provokedByDamage;
        private bool _suppressAutoFacing;
        private float _lastTeleportTime = -999f;
        private float _lastHitReactionTime = -999f;
        private int _bossAgentTypeId = int.MinValue;
        private NavMeshPath _navPath;
        private BossAttackMode _currentAttackMode = BossAttackMode.RangedSpellcast;
        private float? _arenaBarrierMinX;
        private float? _arenaBarrierMaxX;

        private readonly struct AfterimageRendererEntry
        {
            public readonly SkinnedMeshRenderer Skinned;
            public readonly MeshRenderer StaticRenderer;
            public readonly MeshFilter StaticFilter;
            public readonly int SubmeshIndex;

            public AfterimageRendererEntry(SkinnedMeshRenderer skinned, int submeshIndex)
            {
                Skinned = skinned;
                StaticRenderer = null;
                StaticFilter = null;
                SubmeshIndex = submeshIndex;
            }

            public AfterimageRendererEntry(MeshRenderer staticRenderer, MeshFilter staticFilter, int submeshIndex)
            {
                Skinned = null;
                StaticRenderer = staticRenderer;
                StaticFilter = staticFilter;
                SubmeshIndex = submeshIndex;
            }
        }

        private sealed class AfterimageMaterialGroup
        {
            public readonly Material SourceMaterial;
            public readonly List<AfterimageRendererEntry> Entries = new();

            public AfterimageMaterialGroup(Material sourceMaterial)
            {
                SourceMaterial = sourceMaterial;
            }
        }

        private sealed class Ghost
        {
            public Mesh Mesh;
            public MeshRenderer Renderer;
            public float SpawnTime;
            public float Duration;
            public Color BaseColor;
            public Color RimColor;
        }

        public Health.Health Health => _health;
        public BossAttackMode CurrentAttackMode => _currentAttackMode;
        public string LastAnimationState { get; private set; } = string.Empty;
        public Vector3 LastEnergyBallSpawnPosition { get; private set; }
        public int TotalMeleeAttacks { get; private set; }
        public int TotalMeleeWhiffs { get; private set; }
        public int TotalRangedAttacks { get; private set; }
        public int TotalTeleportAttempts { get; private set; }
        public int TotalTeleportArrivals { get; private set; }
        public int TotalChaseSteps { get; private set; }
        public int TotalRetreatsToHome { get; private set; }
        public int EnergyBallsSpawned { get; private set; }
        public int TotalAfterimagesSpawned { get; private set; }
        public int TotalHitReactions { get; private set; }
        public string LastNavState { get; private set; } = "Idle";
        public string LastImpactAnimState { get; private set; } = string.Empty;
        public float LastImpactNormalizedTime { get; private set; }
        public bool LastImpactDealtDamage { get; private set; }
        public bool IsScytheHitWindowActive { get; private set; }
        public int BlockedOutOfRangeHits { get; private set; }
        public float ArenaRadius => _arenaRadius;
        public float ArenaMaxHeightDiff => _arenaMaxHeightDiff;
        public float SwordRange => _swordRange;
        public Vector3 HomePosition => _home;
        public int AfterimagePoolSize => _ghosts.Length;
        public int AfterimageSourceRendererCount { get; private set; }
        public int AfterimageSubmeshCount => _afterimageGroups.Count;
        public Material AfterimageMaterial => _afterimageMaterial;
        public bool IsWarningLineActive => _warning && _warning.enabled;
        public int ActiveAfterimageCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _ghosts.Length; i++)
                {
                    if (_ghosts[i] != null && _ghosts[i].Renderer && _ghosts[i].Renderer.enabled)
                        count++;
                }
                return count;
            }
        }
        public bool IsPhaseTwo => _phaseTwo;
        public Transform SpellCastSocket => _spellCastSocket;
        public Transform ScytheTipSocket => _scytheTipSocket;

        private readonly struct DefeatGroundingSource
        {
            public readonly SkinnedMeshRenderer Skin;
            public readonly bool[] VertexMask;

            public DefeatGroundingSource(SkinnedMeshRenderer skin, bool[] vertexMask)
            {
                Skin = skin;
                VertexMask = vertexMask;
            }
        }

        internal async UniTask PlayDefeat(CancellationToken cancellationToken)
        {
            Vector3 ground = ResolveDefeatGround();
            transform.position = ground;
            if (_animator && _animator.isActiveAndEnabled && _animator.HasState(0, BaseDeathStateHash))
            {
                AnimatorUpdateMode updateMode = _animator.updateMode;
                AnimatorCullingMode cullingMode = _animator.cullingMode;
                _animator.updateMode = AnimatorUpdateMode.UnscaledTime;
                _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                Vector3 visualPosition = _visual.localPosition;
                SkinnedMeshRenderer[] skins = _visual.GetComponentsInChildren<SkinnedMeshRenderer>();
                List<DefeatGroundingSource> groundingSources = BuildDefeatGroundingSources(skins);
                var mesh = new Mesh { name = "Boss Defeat Grounding" };
                var vertices = new List<Vector3>();
                try
                {
                    _animator.Play(BaseDeathStateHash, 0, 0f);
                    _animator.Update(0f);
                    // Include the first rendered pose, after this frame's Animator evaluation.
                    if (await UniTask.Yield(PlayerLoopTiming.LastPreLateUpdate, cancellationToken,
                            cancelImmediately: true).SuppressCancellationThrow())
                        return;

                    while (_animator && _animator.isActiveAndEnabled)
                    {
                        AnimatorStateInfo state = _animator.GetCurrentAnimatorStateInfo(0);
                        if (state.fullPathHash != BaseDeathStateHash)
                            break;
                        GroundDefeatPose(ground.y, groundingSources, mesh, vertices);
                        if (state.normalizedTime >= 1f)
                        {
                            await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate, cancellationToken,
                                cancelImmediately: true).SuppressCancellationThrow();
                            break;
                        }
                        // Animator poses are ready by the end of PreLateUpdate, before camera rendering.
                        if (await UniTask.NextFrame(PlayerLoopTiming.LastPreLateUpdate, cancellationToken,
                                cancelImmediately: true)
                                .SuppressCancellationThrow())
                            return;
                    }
                }
                finally
                {
                    Destroy(mesh);
                    if (_visual)
                    {
                        _visual.gameObject.SetActive(false);
                        _visual.localPosition = visualPosition;
                    }
                    if (_animator)
                    {
                        _animator.updateMode = updateMode;
                        _animator.cullingMode = cullingMode;
                    }
                }
                return;
            }

            if (_visual)
                _visual.gameObject.SetActive(false);
        }

        private Vector3 ResolveDefeatGround()
        {
            // Use the arena floor as the reference even if the lethal hit arrived above it.
            Vector3 position = new(transform.position.x, _home.y, transform.position.z);
            Vector3 fallback = _home;
            if (NavMesh.SamplePosition(position, out NavMeshHit navHit, 3.5f, CreateBossNavFilter()) &&
                IsInsideCombatZone(navHit.position))
            {
                position.y = navHit.position.y;
                fallback = navHit.position;
            }
            else
                position = _home;

            return Physics.Raycast(position + Vector3.up, Vector3.down, out RaycastHit floor, 2f, _obstacles,
                QueryTriggerInteraction.Ignore) ? floor.point : fallback;
        }

        private List<DefeatGroundingSource> BuildDefeatGroundingSources(SkinnedMeshRenderer[] skins)
        {
            var bodySources = new List<DefeatGroundingSource>();
            var fallbackSources = new List<DefeatGroundingSource>();
            var weights = new List<BoneWeight>();

            foreach (var skin in skins)
            {
                if (!skin || !skin.sharedMesh || System.Array.IndexOf(_weaponRenderers, skin) >= 0)
                    continue;

                fallbackSources.Add(new DefeatGroundingSource(skin, null));
                Transform[] bones = skin.bones;
                if (bones == null || bones.Length == 0)
                    continue;

                bool[] coreBone = new bool[bones.Length];
                bool hasAnyCoreBone = false;
                bool hasNonCoreBone = false;
                for (int i = 0; i < bones.Length; i++)
                {
                    if (bones[i] && IsDefeatBodyBone(bones[i].name))
                    {
                        coreBone[i] = true;
                        hasAnyCoreBone = true;
                    }
                    else
                    {
                        hasNonCoreBone = true;
                    }
                }

                if (!hasAnyCoreBone)
                    continue;

                if (!hasNonCoreBone)
                {
                    bodySources.Add(new DefeatGroundingSource(skin, null));
                    continue;
                }

                weights.Clear();
                skin.sharedMesh.GetBoneWeights(weights);
                int vertexCount = skin.sharedMesh.vertexCount;
                if (weights.Count < vertexCount)
                {
                    bodySources.Add(new DefeatGroundingSource(skin, null));
                    continue;
                }

                bool[] vertexMask = new bool[vertexCount];
                int matched = 0;
                for (int i = 0; i < vertexCount; i++)
                {
                    int boneIndex = weights[i].boneIndex0;
                    if (boneIndex >= 0 && boneIndex < coreBone.Length && coreBone[boneIndex])
                    {
                        vertexMask[i] = true;
                        matched++;
                    }
                }

                if (matched == vertexCount)
                    bodySources.Add(new DefeatGroundingSource(skin, null));
                else if (matched > 0)
                    bodySources.Add(new DefeatGroundingSource(skin, vertexMask));
            }

            return bodySources.Count > 0 ? bodySources : fallbackSources;
        }

        private static bool IsDefeatBodyBone(string boneName)
        {
            if (string.IsNullOrEmpty(boneName))
                return false;

            string lower = boneName.ToLowerInvariant();
            // Exclude dangling chains, cloth fringes, standards, skulls, and rig helpers
            // so hanging accessories cannot hoist the fallen body above the floor.
            if (lower.Contains("chain") || lower.Contains("toga") || lower.Contains("shtandart") ||
                lower.Contains("scull") || lower.Contains("colchuga") || lower.Contains("sceleton") ||
                lower.Contains("ctrl") || lower.Contains("ik"))
                return false;

            return lower.Contains("hips") || lower.Contains("spine") || lower.Contains("neck") ||
                   lower.EndsWith("_head") || lower == "head" ||
                   lower.Contains("upleg") || lower.Contains("leftleg") || lower.Contains("rightleg") ||
                   lower.Contains("foot") || lower.Contains("toe") ||
                   lower.Contains("shoulder") || lower.Contains("arm") || lower.Contains("hand");
        }

        private void GroundDefeatPose(float defaultFloorY, List<DefeatGroundingSource> sources, Mesh mesh,
            List<Vector3> vertices)
        {
            float bottom = float.PositiveInfinity;
            Vector3 contactPoint = Vector3.zero;
            for (int s = 0; s < sources.Count; s++)
            {
                SkinnedMeshRenderer skin = sources[s].Skin;
                if (!skin || !skin.enabled || !skin.gameObject.activeInHierarchy || !skin.sharedMesh)
                    continue;

                // Bake into unscaled renderer space before applying its world matrix.
                skin.BakeMesh(mesh, useScale: true);
                mesh.GetVertices(vertices);
                bool[] vertexMask = sources[s].VertexMask;
                Matrix4x4 localToWorld = skin.localToWorldMatrix;
                for (int i = 0; i < vertices.Count; i++)
                {
                    if (vertexMask != null && (i >= vertexMask.Length || !vertexMask[i]))
                        continue;

                    Vector3 worldPoint = localToWorld.MultiplyPoint3x4(vertices[i]);
                    if (worldPoint.y < bottom)
                    {
                        bottom = worldPoint.y;
                        contactPoint = worldPoint;
                    }
                }
            }

            if (float.IsPositiveInfinity(bottom))
                return;

            float floorY = Physics.Raycast(new Vector3(contactPoint.x, defaultFloorY + 1.5f, contactPoint.z),
                Vector3.down, out RaycastHit floor, 3f, _obstacles, QueryTriggerInteraction.Ignore)
                ? floor.point.y
                : defaultFloorY;
            _visual.position += Vector3.up * (floorY - bottom);
        }

        private void Awake()
        {
            // Time.deltaTime reports the fixed step inside FixedUpdate. EarlyUpdate sees the
            // same render delta that the TravelShot coroutine will use after the fixed batch.
            Observable.EveryUpdate(UnityFrameProvider.EarlyUpdate).Subscribe(_ =>
            {
                _volleyRenderTime = Time.timeAsDouble;
                _volleyRenderDelta = Time.deltaTime;
                _volleyRenderFrame = Time.frameCount;
            }).AddTo(this);

            _navPath = new NavMeshPath();
            for (int i = 0; i < _shots.Length; i++)
            {
                var shot = new GameObject("Boss Projectile Trail").AddComponent<LineRenderer>();
                shot.transform.SetParent(transform, false);
                shot.sharedMaterial = _warning.sharedMaterial;
                shot.positionCount = 2;
                shot.enabled = false;
                _shots[i] = shot;
            }
            _ghostProperties = new MaterialPropertyBlock();
            _usesSandevistanShader = _afterimageMaterial && _afterimageMaterial.HasProperty(AfterimageAlpha);
            bool supportsAfterimage = _afterimageMaterial &&
                (_usesSandevistanShader || _afterimageMaterial.HasProperty(DitherAlpha));
            if (supportsAfterimage)
            {
                BuildAfterimageSources();
                if (_afterimageGroups.Count > 0)
                {
                    _bakeScratchMesh = new Mesh { name = "Boss Afterimage Bake Scratch" };
                    _bakeScratchMesh.MarkDynamic();
                    _combinedSubmeshTriangles = new List<int>[_afterimageGroups.Count];
                    for (int g = 0; g < _afterimageGroups.Count; g++)
                        _combinedSubmeshTriangles[g] = new List<int>(4096);

                    for (int i = 0; i < _ghosts.Length; i++)
                    {
                        var ghost = new GameObject("Boss Afterimage");
                        ghost.transform.SetParent(transform.parent, false);
                        var mesh = new Mesh { name = "Boss Afterimage Pose" };
                        mesh.MarkDynamic();
                        ghost.AddComponent<MeshFilter>().sharedMesh = mesh;
                        var renderer = ghost.AddComponent<MeshRenderer>();
                        renderer.sharedMaterials = _afterimageGroupMaterials;
                        renderer.shadowCastingMode = ShadowCastingMode.Off;
                        renderer.receiveShadows = false;
                        renderer.enabled = false;
                        _ghosts[i] = new Ghost { Mesh = mesh, Renderer = renderer };
                    }
                }
            }
            if (_health)
                _health.SetIncomingDamageValidator(
                    CanAcceptIncomingDamage,
                    IsIncomingDamageEligible,
                    CanAcceptImpactPosition,
                    IsInsideCombatZone);
            StopFight();
            _visual.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (_health)
                _health.SetIncomingDamageValidator(null);
            UnsubscribeCharacterEvents();
            ClearActiveOrbs();
            for (int i = 0; i < _ghosts.Length; i++)
            {
                var ghost = _ghosts[i];
                if (ghost != null)
                {
                    if (ghost.Mesh)
                        Destroy(ghost.Mesh);
                    if (ghost.Renderer)
                        Destroy(ghost.Renderer.gameObject);
                    _ghosts[i] = null;
                }
            }
            if (_bakeScratchMesh)
            {
                Destroy(_bakeScratchMesh);
                _bakeScratchMesh = null;
            }
            if (_afterimageGroupMaterials != null)
            {
                for (int i = 0; i < _afterimageGroupMaterials.Length; i++)
                {
                    if (_afterimageGroupMaterials[i])
                        Destroy(_afterimageGroupMaterials[i]);
                }
                _afterimageGroupMaterials = null;
            }
        }

        private void BuildAfterimageSources()
        {
            _afterimageGroups.Clear();
            AfterimageSourceRendererCount = 0;
            var groupLookup = new Dictionary<Material, int>();

            int GetOrAddGroup(Material sourceMaterial)
            {
                Material key = sourceMaterial ? sourceMaterial : _afterimageMaterial;
                if (groupLookup.TryGetValue(key, out int existingIndex))
                    return existingIndex;
                int index = _afterimageGroups.Count;
                groupLookup[key] = index;
                _afterimageGroups.Add(new AfterimageMaterialGroup(sourceMaterial));
                return index;
            }

            Transform searchRoot = _visual ? _visual : transform;
            var skinnedRenderers = searchRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < skinnedRenderers.Length; i++)
            {
                var smr = skinnedRenderers[i];
                if (!smr || !smr.sharedMesh)
                    continue;
                int subMeshCount = smr.sharedMesh.subMeshCount;
                var mats = smr.sharedMaterials;
                for (int s = 0; s < subMeshCount; s++)
                {
                    Material mat = (mats != null && s < mats.Length) ? mats[s] : smr.sharedMaterial;
                    int groupIndex = GetOrAddGroup(mat);
                    _afterimageGroups[groupIndex].Entries.Add(new AfterimageRendererEntry(smr, s));
                }
                AfterimageSourceRendererCount++;
            }

            var meshRenderers = searchRoot.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < meshRenderers.Length; i++)
            {
                var mr = meshRenderers[i];
                if (!mr)
                    continue;
                var mf = mr.GetComponent<MeshFilter>();
                if (!mf || !mf.sharedMesh)
                    continue;
                int subMeshCount = mf.sharedMesh.subMeshCount;
                var mats = mr.sharedMaterials;
                for (int s = 0; s < subMeshCount; s++)
                {
                    Material mat = (mats != null && s < mats.Length) ? mats[s] : mr.sharedMaterial;
                    int groupIndex = GetOrAddGroup(mat);
                    _afterimageGroups[groupIndex].Entries.Add(new AfterimageRendererEntry(mr, mf, s));
                }
                AfterimageSourceRendererCount++;
            }

            if (_afterimageGroups.Count == 0 && _afterimageSource && _afterimageSource.sharedMesh)
            {
                int groupIndex = GetOrAddGroup(_afterimageSource.sharedMaterial);
                _afterimageGroups[groupIndex].Entries.Add(new AfterimageRendererEntry(_afterimageSource, 0));
                AfterimageSourceRendererCount = 1;
            }

            _afterimageGroupMaterials = new Material[_afterimageGroups.Count];
            for (int g = 0; g < _afterimageGroups.Count; g++)
            {
                Material sourceMat = _afterimageGroups[g].SourceMaterial;
                var ghostMat = new Material(_afterimageMaterial)
                {
                    name = sourceMat
                        ? $"{_afterimageMaterial.name}_{sourceMat.name}"
                        : $"{_afterimageMaterial.name}_{g}"
                };

                if (sourceMat && ghostMat.HasProperty(AfterimageBaseMap))
                {
                    Texture baseTex = null;
                    Vector2 texScale = Vector2.one;
                    Vector2 texOffset = Vector2.zero;
                    if (sourceMat.HasProperty(AfterimageBaseMap) && sourceMat.GetTexture(AfterimageBaseMap))
                    {
                        baseTex = sourceMat.GetTexture(AfterimageBaseMap);
                        texScale = sourceMat.GetTextureScale(AfterimageBaseMap);
                        texOffset = sourceMat.GetTextureOffset(AfterimageBaseMap);
                    }
                    else if (sourceMat.HasProperty(LegacyMainTex) && sourceMat.GetTexture(LegacyMainTex))
                    {
                        baseTex = sourceMat.GetTexture(LegacyMainTex);
                        texScale = sourceMat.GetTextureScale(LegacyMainTex);
                        texOffset = sourceMat.GetTextureOffset(LegacyMainTex);
                    }

                    if (baseTex)
                    {
                        ghostMat.SetTexture(AfterimageBaseMap, baseTex);
                        ghostMat.SetTextureScale(AfterimageBaseMap, texScale);
                        ghostMat.SetTextureOffset(AfterimageBaseMap, texOffset);
                    }
                }

                _afterimageGroupMaterials[g] = ghostMat;
            }
        }

        public bool TryGetVisualBounds(out Bounds bounds)
        {
            bounds = default;
            if (!_visual)
                return false;

            bool hasBounds = false;
            var renderers = _visual.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (!r || r is ParticleSystemRenderer || r is LineRenderer)
                    continue;
                if (!r.enabled || !r.gameObject.activeInHierarchy)
                    continue;
                if (!hasBounds)
                {
                    bounds = r.bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(r.bounds);
                }
            }
            return hasBounds;
        }

        private void Update()
        {
            if (_fight != null && !_suppressAutoFacing && Target)
                RotateTowardsTarget(_turnSpeed * Time.deltaTime);

            float now = Time.time;
            for (int i = 0; i < _ghosts.Length; i++)
            {
                var ghost = _ghosts[i];
                if (ghost == null || !ghost.Renderer || !ghost.Renderer.enabled)
                    continue;
                float elapsed = now - ghost.SpawnTime;
                if (elapsed >= ghost.Duration)
                {
                    ghost.Renderer.enabled = false;
                    continue;
                }

                float t = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, ghost.Duration));
                float fade = (1f - t) * (1f - t);
                _ghostProperties.Clear();
                if (_usesSandevistanShader)
                {
                    _ghostProperties.SetColor(AfterimageBaseColor, ghost.BaseColor);
                    _ghostProperties.SetColor(AfterimageRimColor, ghost.RimColor);
                    _ghostProperties.SetFloat(AfterimageAlpha, fade);
                }
                else
                {
                    _ghostProperties.SetFloat(DitherAlpha, fade);
                }
                ghost.Renderer.SetPropertyBlock(_ghostProperties);
            }
        }

        public void ResetFight(Transform spawn)
        {
            StopFight();
            transform.SetPositionAndRotation(spawn.position, spawn.rotation);
            _home = spawn.position;
            _health.RestoreFullHealth();
            _phaseTwo = false;
            _meleeSwingIndex = 0;
            _provokedByDamage = false;
            _suppressAutoFacing = false;
            _lastTeleportTime = -999f;
            _lastHitReactionTime = -999f;
            _currentAttackMode = BossAttackMode.RangedSpellcast;
            TotalMeleeAttacks = 0;
            TotalMeleeWhiffs = 0;
            TotalRangedAttacks = 0;
            TotalTeleportAttempts = 0;
            TotalTeleportArrivals = 0;
            TotalChaseSteps = 0;
            TotalRetreatsToHome = 0;
            EnergyBallsSpawned = 0;
            TotalAfterimagesSpawned = 0;
            TotalHitReactions = 0;
            LastNavState = "Idle";
            LastImpactAnimState = string.Empty;
            LastImpactNormalizedTime = 0f;
            LastImpactDealtDamage = false;
            IsScytheHitWindowActive = false;
            BlockedOutOfRangeHits = 0;
            LastEnergyBallSpawnPosition = Vector3.zero;
            if (_enhancedWeapon)
                _enhancedWeapon.enabled = false;
            if (_scytheEnhanceVfx)
                _scytheEnhanceVfx.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            foreach (var renderer in _weaponRenderers)
            {
                if (renderer)
                    renderer.enabled = true;
            }
            _visual.gameObject.SetActive(true);
            ClearHitReactionLayer(immediate: true);
            PlayAnimation("Idle", 0.05f);
        }

        public void StartFight(CharacterSwitchController characters)
        {
            UnsubscribeCharacterEvents();
            _characters = characters;
            if (_characters)
            {
                _characters.OnCharacterDied += OnCharacterDied;
                _characters.SetCompanionBoss(this);
            }
            if (_health)
                _health.OnDamaged += OnBossDamaged;
            _hurtbox.enabled = true;
            _fight = StartCoroutine(Fight());
        }

        public void StopFight()
        {
            UnsubscribeCharacterEvents();
            foreach (CompanionHazard hazard in _companionHazards)
                hazard.IsActive = false;
            _companionHazards.Clear();
            if (_characters)
                _characters.SetCompanionBoss(null);
            ++_generation;
            if (_fight != null)
                StopCoroutine(_fight);
            _fight = null;
            _provokedByDamage = false;
            _suppressAutoFacing = false;
            IsScytheHitWindowActive = false;
            ClearHitReactionLayer(immediate: true);
            _warning.enabled = false;
            _hurtbox.enabled = false;
            ClearActiveOrbs();
            foreach (var shot in _shots)
            {
                if (shot)
                    shot.enabled = false;
            }
            foreach (var ghost in _ghosts)
            {
                if (ghost != null && ghost.Renderer)
                    ghost.Renderer.enabled = false;
            }
            if (_spellChargeVfx)
                _spellChargeVfx.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (_scytheEnhanceVfx)
                _scytheEnhanceVfx.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (_impact)
                _impact.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        private void UnsubscribeCharacterEvents()
        {
            if (_characters)
                _characters.OnCharacterDied -= OnCharacterDied;
            if (_health)
                _health.OnDamaged -= OnBossDamaged;
        }

        private void OnBossDamaged(float damage, KoiCamera.CameraImpulseData _)
        {
            if (damage > 0f)
                _provokedByDamage = true;
        }

        private void OnCharacterDied(Transform deadTarget, Transform livingReplacement)
        {
            if (!livingReplacement)
                StopFight();
        }

        private Transform Target => _characters ? _characters.LivingPlayerTransform : null;

        private bool EvaluateMeleeMode(float distance)
        {
            if (_currentAttackMode == BossAttackMode.MeleeScythe)
            {
                if (distance > _rangedMinDistance)
                    _currentAttackMode = BossAttackMode.RangedSpellcast;
            }
            else
            {
                if (distance <= _swordRange)
                    _currentAttackMode = BossAttackMode.MeleeScythe;
            }
            return _currentAttackMode == BossAttackMode.MeleeScythe;
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        public void SetArenaBarrierBounds(float? minX, float? maxX)
        {
            _arenaBarrierMinX = minX;
            _arenaBarrierMaxX = maxX;
        }

        private bool IsInsideCombatZone(Vector3 worldPos)
        {
            if (_arenaBarrierMinX.HasValue && worldPos.x < _arenaBarrierMinX.Value)
                return false;
            if (_arenaBarrierMaxX.HasValue && worldPos.x > _arenaBarrierMaxX.Value)
                return false;
            return Mathf.Abs(worldPos.y - _home.y) <= _arenaMaxHeightDiff &&
                   HorizontalDistance(_home, worldPos) <= _arenaRadius;
        }

        private Vector3 GetTargetFloorPosition(Transform target)
        {
            Vector3 pos = target.position;
            if (target.TryGetComponent<Collider>(out var col) && col.enabled)
                pos.y = col.bounds.min.y;
            return pos;
        }

        private bool IsTargetInsideCombatZone(Transform target)
        {
            return target && IsInsideCombatZone(GetTargetFloorPosition(target));
        }

        public bool CanAcceptIncomingDamage(EntityIdentity instigator, Vector3? attackOrigin)
        {
            bool allowed = IsIncomingDamageEligible(instigator, attackOrigin, null);
            if (!allowed)
                BlockedOutOfRangeHits++;
            return allowed;
        }

        private bool CanAcceptImpactPosition(Vector3 impactPosition)
        {
            bool allowed = IsInsideCombatZone(impactPosition);
            if (!allowed)
                BlockedOutOfRangeHits++;
            return allowed;
        }

        private bool IsIncomingDamageEligible(EntityIdentity instigator, Vector3? attackOrigin, Vector3? sourceFloor)
        {
            if (_fight == null || !_health || _health.IsDead)
                return false;
            if (!instigator)
                return attackOrigin.HasValue && IsInsideCombatZone(attackOrigin.Value);
            if (instigator.TryGetComponent<Health.Health>(out var attackerHealth) &&
                (attackerHealth.IsDead || (_characters && !_characters.TryGetBossTarget(attackerHealth, out _))))
                return false;

            return IsInsideCombatZone(sourceFloor ?? GetTargetFloorPosition(instigator.transform)) &&
                (!attackOrigin.HasValue || IsInsideCombatZone(attackOrigin.Value));
        }

        private bool CanTeleportNow()
        {
            return Time.time - _lastTeleportTime >= _teleportCooldown;
        }

        private int ResolveBossAgentTypeId()
        {
            if (_bossAgentTypeId != int.MinValue)
                return _bossAgentTypeId;

            int count = NavMesh.GetSettingsCount();
            int mediumFallback = int.MinValue;
            int firstFallback = 0;
            for (int i = 0; i < count; i++)
            {
                NavMeshBuildSettings settings = NavMesh.GetSettingsByIndex(i);
                if (i == 0)
                    firstFallback = settings.agentTypeID;
                string name = NavMesh.GetSettingsNameFromID(settings.agentTypeID);
                if (string.Equals(name, "Large", System.StringComparison.OrdinalIgnoreCase))
                {
                    _bossAgentTypeId = settings.agentTypeID;
                    return _bossAgentTypeId;
                }
                if (string.Equals(name, "Medium", System.StringComparison.OrdinalIgnoreCase))
                    mediumFallback = settings.agentTypeID;
            }

            _bossAgentTypeId = mediumFallback != int.MinValue ? mediumFallback : firstFallback;
            return _bossAgentTypeId;
        }

        private NavMeshQueryFilter CreateBossNavFilter()
        {
            return new NavMeshQueryFilter
            {
                agentTypeID = ResolveBossAgentTypeId(),
                areaMask = NavMesh.AllAreas
            };
        }

        private IEnumerator WaitRecovery(float duration)
        {
            float elapsed = 0f;
            float waitTime = Mathf.Min(duration, 0.75f);
            while (elapsed < waitTime)
            {
                if (!Target)
                    yield break;
                if (_provokedByDamage && HorizontalDistance(transform.position, Target.position) > _swordRange)
                    yield break;
                elapsed += Time.deltaTime;
                yield return null;
            }
        }

        private IEnumerator HandlePostTeleportLanding(System.Action<bool> onSkipRecovery)
        {
            if (!Target)
            {
                onSkipRecovery?.Invoke(false);
                yield break;
            }

            Face(Target.position);
            float landingDistance = HorizontalDistance(transform.position, Target.position);
            float meleeReach = _swordRange + 0.8f;

            if (landingDistance <= meleeReach)
            {
                _currentAttackMode = BossAttackMode.MeleeScythe;
                yield return Slash(whiffOnly: false);
                onSkipRecovery?.Invoke(false);
            }
            else
            {
                // Target dodged during the fixed 0.5s teleport telegraph: visual whiff (0 damage) then immediate follow-up chase.
                _currentAttackMode = BossAttackMode.MeleeScythe;
                yield return Slash(whiffOnly: true);
                if (Target && IsTargetInsideCombatZone(Target) &&
                    HorizontalDistance(transform.position, Target.position) > _swordRange)
                {
                    yield return ChaseTargetAlongNavMesh(_swordRange * 1.25f, 1.4f);
                }
                onSkipRecovery?.Invoke(true);
            }
        }

        private IEnumerator ChaseTargetAlongNavMesh(float stopDistance, float maxDuration, System.Action<bool> onMoved = null)
        {
            if (!Target || !IsTargetInsideCombatZone(Target))
            {
                onMoved?.Invoke(false);
                yield break;
            }

            NavMeshQueryFilter filter = CreateBossNavFilter();
            _navPath ??= new NavMeshPath();

            float elapsed = 0f;
            float repathTimer = 0f;
            int cornerIndex = 1;
            bool movedAny = false;
            bool pathValid = false;

            PlayAnimation("Walk", 0.1f);
            LastNavState = "Chasing";

            while (elapsed < maxDuration)
            {
                if (!Target || !IsTargetInsideCombatZone(Target))
                    break;

                float distToTarget = HorizontalDistance(transform.position, Target.position);
                if (distToTarget <= stopDistance)
                {
                    movedAny = true;
                    break;
                }

                if (repathTimer <= 0f || !pathValid || cornerIndex >= _navPath.corners.Length)
                {
                    repathTimer = 0.25f;
                    Vector3 goalSample = new Vector3(Target.position.x, _home.y, Target.position.z);
                    bool hasStart = NavMesh.SamplePosition(transform.position, out var startHit, 3.5f, filter);
                    bool hasGoal = NavMesh.SamplePosition(goalSample, out var goalHit, 3.5f, filter);
                    pathValid = hasStart && hasGoal &&
                                NavMesh.CalculatePath(startHit.position, goalHit.position, filter, _navPath) &&
                                _navPath.status != NavMeshPathStatus.PathInvalid &&
                                _navPath.corners.Length >= 2;
                    cornerIndex = 1;
                    if (!pathValid)
                    {
                        LastNavState = "PathFailed";
                        break;
                    }
                }

                Vector3 waypoint = _navPath.corners[cornerIndex];
                Vector3 toWaypoint = waypoint - transform.position;
                toWaypoint.y = 0f;
                float step = _chaseSpeed * Time.deltaTime;
                if (toWaypoint.magnitude <= Mathf.Max(0.35f, step))
                {
                    cornerIndex++;
                    if (cornerIndex >= _navPath.corners.Length)
                        repathTimer = 0f;
                }
                else
                {
                    Vector3 nextPos = transform.position + toWaypoint.normalized * step;
                    if (NavMesh.SamplePosition(nextPos, out var stepHit, 2.5f, filter) &&
                        Mathf.Abs(stepHit.position.y - _home.y) <= _arenaMaxHeightDiff)
                    {
                        nextPos = stepHit.position;
                    }
                    else
                    {
                        nextPos.y = _home.y;
                    }
                    transform.position = nextPos;
                    movedAny = true;
                    TotalChaseSteps++;
                }

                elapsed += Time.deltaTime;
                repathTimer -= Time.deltaTime;
                yield return null;
            }

            if (movedAny)
                LastNavState = "ChaseComplete";
            onMoved?.Invoke(movedAny);
        }

        private IEnumerator ReturnToHomeOrReposition()
        {
            LastNavState = "ReturnHome";
            if (HorizontalDistance(transform.position, _home) > 3.5f)
            {
                TotalRetreatsToHome++;
                NavMeshQueryFilter filter = CreateBossNavFilter();
                _navPath ??= new NavMeshPath();
                bool hasStart = NavMesh.SamplePosition(transform.position, out var startHit, 3.5f, filter);
                bool hasHome = NavMesh.SamplePosition(_home, out var homeHit, 3.5f, filter);
                if (hasStart && hasHome &&
                    NavMesh.CalculatePath(startHit.position, homeHit.position, filter, _navPath) &&
                    _navPath.status == NavMeshPathStatus.PathComplete &&
                    _navPath.corners.Length >= 2)
                {
                    _suppressAutoFacing = true;
                    PlayAnimation("Walk", 0.1f);
                    int cornerIndex = 1;
                    float elapsed = 0f;
                    while (elapsed < 3f && cornerIndex < _navPath.corners.Length)
                    {
                        if (Target && IsTargetInsideCombatZone(Target) &&
                            HorizontalDistance(transform.position, Target.position) <= _gunRange)
                            break;

                        Vector3 waypoint = _navPath.corners[cornerIndex];
                        Vector3 toWaypoint = waypoint - transform.position;
                        toWaypoint.y = 0f;
                        if (toWaypoint.sqrMagnitude > 0.001f)
                            Face(waypoint);
                        float step = _chaseSpeed * Time.deltaTime;
                        if (toWaypoint.magnitude <= Mathf.Max(0.4f, step))
                        {
                            transform.position = waypoint;
                            cornerIndex++;
                        }
                        else
                        {
                            transform.position += toWaypoint.normalized * step;
                        }
                        elapsed += Time.deltaTime;
                        yield return null;
                    }
                    _suppressAutoFacing = false;
                }
                else
                {
                    Vector3 departure = transform.position;
                    SpawnSandevistanTrail(departure, _home, _sandevistanGhostCount);
                    transform.position = _home;
                }
            }

            PlayAnimation("Idle", 0.12f);
            if (Target)
                Face(Target.position);
            yield return new WaitForSeconds(0.35f);
        }

        private IEnumerator Fight()
        {
            int consecutiveMelee = 0;
            int consecutiveRanged = 0;
            int phaseTwoRangedCycle = 0;

            while (true)
            {
                if (!Target)
                {
                    yield return null;
                    continue;
                }

                if (!_phaseTwo && _health.CurrentHealthRatio <= 0.5f)
                {
                    _phaseTwo = true;
                    _provokedByDamage = false;
                    yield return Shockwave();
                    if (_enhancedWeapon)
                        _enhancedWeapon.enabled = true;
                    if (_scytheEnhanceVfx)
                        _scytheEnhanceVfx.Play(true);
                    yield return WaitRecovery(_recovery);
                    continue;
                }

                if (!IsTargetInsideCombatZone(Target))
                {
                    _provokedByDamage = false;
                    yield return ReturnToHomeOrReposition();
                    continue;
                }

                float distance = HorizontalDistance(transform.position, Target.position);
                bool useMelee = EvaluateMeleeMode(distance);
                bool skipRecovery = false;

                if (!_phaseTwo)
                {
                    if (useMelee)
                    {
                        _provokedByDamage = false;
                        yield return Slash();
                        consecutiveMelee++;
                        consecutiveRanged = 0;
                        if (consecutiveMelee >= 2)
                        {
                            consecutiveMelee = 0;
                            yield return Backstep();
                            _currentAttackMode = BossAttackMode.RangedSpellcast;
                            yield return Gun(_gunShots);
                            consecutiveRanged = 1;
                        }
                    }
                    else if (distance <= _gunRange)
                    {
                        bool provokedGapClose = _provokedByDamage && distance > _teleportRange * 0.85f;
                        if (provokedGapClose)
                        {
                            _provokedByDamage = false;
                            if (CanTeleportNow())
                            {
                                yield return TeleportNear(4.0f, true, allowStepTowardTarget: true);
                                if (_lastTeleportArrived && Target)
                                {
                                    if (_lastTeleportWasDirectToTarget)
                                    {
                                        yield return HandlePostTeleportLanding(skip => skipRecovery = skip);
                                        if (!skipRecovery)
                                            consecutiveMelee = 1;
                                    }
                                    else
                                    {
                                        yield return ChaseTargetAlongNavMesh(_swordRange * 1.4f, 1.5f);
                                        skipRecovery = true;
                                    }
                                }
                                else
                                {
                                    bool moved = false;
                                    yield return ChaseTargetAlongNavMesh(_swordRange * 1.15f, 1.8f, m => moved = m);
                                    if (!moved)
                                        yield return ReturnToHomeOrReposition();
                                    skipRecovery = true;
                                }
                            }
                            else
                            {
                                bool moved = false;
                                yield return ChaseTargetAlongNavMesh(_teleportRange * 0.75f, 1.6f, m => moved = m);
                                if (!moved)
                                    yield return ReturnToHomeOrReposition();
                                skipRecovery = true;
                            }
                        }
                        else
                        {
                            _provokedByDamage = false;
                            yield return Gun(_gunShots);
                            consecutiveRanged++;
                            consecutiveMelee = 0;
                            if (consecutiveRanged >= 1 && CanTeleportNow())
                            {
                                consecutiveRanged = 0;
                                yield return TeleportNear(4.0f, true, allowStepTowardTarget: true);
                                if (_lastTeleportArrived && Target)
                                {
                                    if (_lastTeleportWasDirectToTarget)
                                    {
                                        yield return HandlePostTeleportLanding(skip => skipRecovery = skip);
                                        if (!skipRecovery)
                                            consecutiveMelee = 1;
                                    }
                                    else
                                    {
                                        yield return ChaseTargetAlongNavMesh(_swordRange * 1.4f, 1.5f);
                                        skipRecovery = true;
                                    }
                                }
                                else if (Target)
                                {
                                    bool moved = false;
                                    yield return ChaseTargetAlongNavMesh(_swordRange * 1.2f, 1.6f, m => moved = m);
                                    if (!moved)
                                        yield return ReturnToHomeOrReposition();
                                    skipRecovery = true;
                                }
                            }
                        }
                    }
                    else
                    {
                        // Target is beyond gun range (e.g., 32m) but inside combat zone: gap-close via step teleport + NavMesh chase.
                        _provokedByDamage = false;
                        consecutiveMelee = 0;
                        consecutiveRanged = 0;
                        if (CanTeleportNow())
                        {
                            yield return TeleportNear(4.0f, true, allowStepTowardTarget: true);
                            if (_lastTeleportArrived && Target)
                            {
                                if (_lastTeleportWasDirectToTarget)
                                {
                                    yield return HandlePostTeleportLanding(skip => skipRecovery = skip);
                                    if (!skipRecovery)
                                        consecutiveMelee = 1;
                                }
                                else
                                {
                                    bool moved = false;
                                    yield return ChaseTargetAlongNavMesh(_swordRange * 1.4f, 1.6f, m => moved = m);
                                    if (!moved)
                                        yield return ReturnToHomeOrReposition();
                                    skipRecovery = true;
                                }
                            }
                            else
                            {
                                bool moved = false;
                                yield return ChaseTargetAlongNavMesh(_gunRange * 0.75f, 2.2f, m => moved = m);
                                if (!moved)
                                    yield return ReturnToHomeOrReposition();
                                skipRecovery = true;
                            }
                        }
                        else
                        {
                            bool moved = false;
                            yield return ChaseTargetAlongNavMesh(_gunRange * 0.75f, 2.2f, m => moved = m);
                            if (!moved)
                                yield return ReturnToHomeOrReposition();
                            skipRecovery = true;
                        }
                    }
                }
                else
                {
                    if (useMelee)
                    {
                        _provokedByDamage = false;
                        for (int i = 0; i < _swordCombo; i++)
                            yield return Slash();
                        yield return Backstep();
                        _currentAttackMode = BossAttackMode.RangedSpellcast;
                        yield return Gun(_gunShots);
                    }
                    else if (distance <= _gunRange)
                    {
                        _provokedByDamage = false;
                        switch (phaseTwoRangedCycle)
                        {
                            case 0:
                                yield return Volley(_blade, _bladeCount, _bladeSpeed, 0.65f, true);
                                yield return PredictiveStrike();
                                break;
                            case 1:
                                yield return Gun(Mathf.Min(2, _gunShots));
                                yield return TeleportNear(4.0f, true, allowStepTowardTarget: true, bypassCooldown: true);
                                if (_lastTeleportArrived && Target)
                                    yield return HandlePostTeleportLanding(skip => skipRecovery = skip);
                                break;
                            default:
                                for (int i = 0; i < _afterimageHops; i++)
                                    yield return TeleportNear(i == _afterimageHops - 1 ? 4.0f : 6.0f, true, allowStepTowardTarget: true, bypassCooldown: true);
                                if (_lastTeleportArrived && Target)
                                    yield return HandlePostTeleportLanding(skip => skipRecovery = skip);
                                break;
                        }
                        phaseTwoRangedCycle = (phaseTwoRangedCycle + 1) % 3;
                    }
                    else
                    {
                        _provokedByDamage = false;
                        yield return TeleportNear(4.0f, true, allowStepTowardTarget: true);
                        if (_lastTeleportArrived && Target)
                        {
                            if (_lastTeleportWasDirectToTarget)
                                yield return HandlePostTeleportLanding(skip => skipRecovery = skip);
                            else
                            {
                                yield return ChaseTargetAlongNavMesh(_swordRange * 1.4f, 1.6f);
                                skipRecovery = true;
                            }
                        }
                        else
                        {
                            bool moved = false;
                            yield return ChaseTargetAlongNavMesh(_gunRange * 0.75f, 2.2f, m => moved = m);
                            if (!moved)
                                yield return ReturnToHomeOrReposition();
                            skipRecovery = true;
                        }
                    }
                }

                if (!skipRecovery)
                    yield return WaitRecovery(_recovery);
            }
        }

        private IEnumerator Gun(int count)
        {
            if (Target && HorizontalDistance(transform.position, Target.position) <= _gunRange)
                yield return Volley(_bullet, count, _bulletSpeed, 0.36f, false);
        }

        private Vector3 GetSpellOrigin()
        {
            if (_spellCastSocket)
                return _spellCastSocket.position;
            return _hurtbox.bounds.center + Vector3.up * 0.7f;
        }

        private IEnumerator Volley(ProjectileData projectile, int count, float speed, float radius, bool heavyOrb)
        {
            if (!Target)
                yield break;

            _currentAttackMode = BossAttackMode.RangedSpellcast;
            TotalRangedAttacks++;
            Face(Target.position);
            PlayAnimation("Spellcast", 0.12f);

            if (_spellChargeVfx)
                _spellChargeVfx.Play(true);

            if (_warning)
                _warning.enabled = false;

            // Refresh the upcoming sweep as the hand and the active player move.
            for (int i = 0; i < count; i++)
            {
                var warning = new CompanionHazard
                {
                    Radius = radius,
                    Speed = speed,
                    ImpactAt = Time.time + (i == 0 ? _gunWarning : _shotInterval)
                };
                _companionHazards.Add(warning);
                bool released = false;
                try
                {
                    do
                    {
                        Transform target = Target;
                        if (!target)
                            yield break;

                        Face(target.position);
                        Vector3 origin = GetSpellOrigin();
                        Vector3 direction = (target.position + Vector3.up - origin).normalized;
                        if (direction.sqrMagnitude < 0.001f)
                            direction = transform.forward;
                        UpdateVolleyTrajectory(warning, origin, direction);
                        if (Time.time >= warning.ImpactAt)
                            break;
                        yield return null;
                    } while (true);

                    if (i == 0 && _spellChargeVfx)
                        _spellChargeVfx.Stop(true, ParticleSystemStopBehavior.StopEmitting);

                    LastEnergyBallSpawnPosition = warning.Start;
                    EnergyBallsSpawned++;
                    warning.ImpactAt = Time.time;
                    StartCoroutine(TravelShot(warning, projectile, _generation, _shots[i], heavyOrb));
                    released = true;
                }
                finally
                {
                    if (!released)
                    {
                        EndCompanionHazard(warning);
                        if (i == 0 && _spellChargeVfx)
                            _spellChargeVfx.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                    }
                }
            }
            _warning.enabled = false;
            yield return new WaitForSeconds(0.45f);
        }

        private void UpdateVolleyTrajectory(CompanionHazard hazard, Vector3 origin, Vector3 direction)
        {
            float range = _gunRange;
            if (Physics.Raycast(origin, direction, out var wall, range, _obstacles, QueryTriggerInteraction.Ignore))
                range = wall.distance;

            hazard.Start = origin;
            hazard.End = origin + direction * range;
            hazard.Source = origin;
        }

        private IEnumerator TravelShot(CompanionHazard hazard, ProjectileData projectile,
            int generation, LineRenderer trail, bool heavyOrb)
        {
            Vector3 origin = hazard.Start;
            Vector3 trajectory = hazard.End - origin;
            float range = trajectory.magnitude;
            Vector3 direction = range > 0f ? trajectory / range : transform.forward;
            float radius = hazard.Radius;
            float speed = hazard.Speed;
            float travelled = 0f;
            hazard.LastTravelSampleAt = Time.timeAsDouble;

            GameObject orb = null;
            if (_energyBallPrefab)
            {
                orb = Instantiate(_energyBallPrefab, origin, Quaternion.LookRotation(direction));
                float scale = _energyBallScale * (heavyOrb ? 1.5f : 1f);
                orb.transform.localScale = Vector3.one * scale;
                _activeOrbs.Add(orb);
            }

            trail.startWidth = trail.endWidth = radius * (heavyOrb ? 0.9f : 0.65f);
            Color orbColor = heavyOrb ? new Color(0.25f, 0.95f, 1f) : new Color(0.72f, 0.25f, 1f);
            trail.startColor = trail.endColor = orbColor;

            bool hitSomething = false;
            Vector3 hitPoint = origin + direction * range;

            while (generation == _generation && travelled < range)
            {
                yield return null;
                if (generation != _generation)
                    break;
                float next = Mathf.Min(range, travelled + Time.deltaTime * speed);
                Vector3 start = origin + direction * travelled;
                Vector3 end = origin + direction * next;
                if (orb)
                    orb.transform.position = end;
                trail.SetPosition(0, origin + direction * Mathf.Max(0, next - 1.1f));
                trail.SetPosition(1, end);
                trail.enabled = true;
                if (DamagePlayers(start, end, radius, projectile.Damage, false))
                {
                    hitSomething = true;
                    hitPoint = end;
                    break;
                }
                travelled = next;
                hazard.Start = end;
                hazard.LastTravelSampleAt = Time.timeAsDouble;
            }

            EndCompanionHazard(hazard);
            if (generation == _generation)
                trail.enabled = false;
            if (orb)
            {
                _activeOrbs.Remove(orb);
                Destroy(orb);
            }
            if ((hitSomething || travelled >= range - 0.05f) && generation == _generation && _impact)
            {
                _impact.transform.position = hitPoint;
                _impact.Play(true);
            }
        }

        private void ClearActiveOrbs()
        {
            for (int i = 0; i < _activeOrbs.Count; i++)
            {
                if (_activeOrbs[i])
                    Destroy(_activeOrbs[i]);
            }
            _activeOrbs.Clear();
        }

        private IEnumerator TeleportNear(float distance, bool afterimage, bool allowStepTowardTarget = true, bool bypassCooldown = false)
        {
            _lastTeleportArrived = false;
            _lastTeleportWasDirectToTarget = false;
            if (!Target)
                yield break;
            if (!bypassCooldown && !CanTeleportNow())
                yield break;

            Vector3 target = Target.position;
            if (!IsTargetInsideCombatZone(Target))
                yield break;

            TotalTeleportAttempts++;
            target.y = _home.y;

            bool foundDestination = false;
            Vector3 destination = default;
            float distToTarget = HorizontalDistance(transform.position, target);

            if (distToTarget <= _teleportRange + distance)
            {
                foundDestination = TryGetTeleportDestination(target, distance, out destination);
                if (foundDestination)
                    _lastTeleportWasDirectToTarget = true;
            }

            if (!foundDestination && allowStepTowardTarget)
                foundDestination = TryGetStepTeleportDestination(target, distance, out destination);

            if (!foundDestination)
                yield break;

            // Wait for the teleport wind-up without rendering a circular warning marker,
            // preserving the Sandevistan afterimage trail on departure.
            if (_warning)
                _warning.enabled = false;
            float elapsed = 0f;
            while (elapsed < _teleportWarning)
            {
                if (!Target)
                {
                    if (_warning)
                        _warning.enabled = false;
                    yield break;
                }
                elapsed += Time.deltaTime;
                yield return null;
            }

            Vector3 departure = transform.position;
            if (afterimage)
                SpawnSandevistanTrail(departure, destination, _sandevistanGhostCount);
            transform.position = destination;
            if (Target)
                Face(Target.position);
            PlayAnimation("Jump", 0.08f);
            if (_warning)
                _warning.enabled = false;
            _lastTeleportArrived = true;
            _lastTeleportTime = Time.time;
            TotalTeleportArrivals++;
            LastNavState = "Teleported";
        }

        private bool TryGetTeleportDestination(Vector3 target, float distance, out Vector3 destination)
        {
            NavMeshQueryFilter filter = CreateBossNavFilter();
            _navPath ??= new NavMeshPath();
            bool hasOrigin = NavMesh.SamplePosition(transform.position, out var originHit, 3.5f, filter);

            Vector3 toBoss = Vector3.ProjectOnPlane(transform.position - target, Vector3.up);
            Vector3 baseDir = toBoss.sqrMagnitude > 0.01f ? toBoss.normalized : Vector3.forward;
            float jitter = Random.Range(-30f, 30f);

            for (int i = 0; i < 8; i++)
            {
                float offsetAngle = (i == 0 ? 0f : (i % 2 == 1 ? 1f : -1f) * ((i + 1) / 2) * 45f) + jitter;
                Vector3 dir = Quaternion.Euler(0f, offsetAngle, 0f) * baseDir;
                Vector3 desired = target + dir * distance;
                if (!NavMesh.SamplePosition(desired, out var hit, 2.0f, filter))
                    continue;
                if (!IsInsideCombatZone(hit.position) ||
                    HorizontalDistance(hit.position, transform.position) < 1.5f ||
                    HorizontalDistance(hit.position, transform.position) > _teleportRange + 1.5f ||
                    HorizontalDistance(hit.position, target) < 1.6f)
                    continue;
                if (hasOrigin && (!NavMesh.CalculatePath(originHit.position, hit.position, filter, _navPath) ||
                    _navPath.status != NavMeshPathStatus.PathComplete))
                    continue;
                destination = hit.position;
                return true;
            }
            destination = default;
            return false;
        }

        private bool TryGetStepTeleportDestination(Vector3 target, float desiredDistance, out Vector3 destination)
        {
            NavMeshQueryFilter filter = CreateBossNavFilter();
            _navPath ??= new NavMeshPath();
            if (!NavMesh.SamplePosition(transform.position, out var startHit, 3.5f, filter) ||
                !NavMesh.SamplePosition(target, out var goalHit, 3.5f, filter))
            {
                destination = default;
                return false;
            }

            if (!NavMesh.CalculatePath(startHit.position, goalHit.position, filter, _navPath) ||
                _navPath.status == NavMeshPathStatus.PathInvalid ||
                _navPath.corners.Length < 2)
            {
                destination = default;
                return false;
            }

            float maxHop = Mathf.Max(4f, _teleportRange - 1f);
            float totalDist = HorizontalDistance(startHit.position, goalHit.position);
            float targetTravel = Mathf.Min(maxHop, Mathf.Max(3f, totalDist - desiredDistance));
            float accumulated = 0f;
            Vector3 candidate = startHit.position;

            for (int i = 1; i < _navPath.corners.Length; i++)
            {
                Vector3 segStart = _navPath.corners[i - 1];
                Vector3 segEnd = _navPath.corners[i];
                float segLen = HorizontalDistance(segStart, segEnd);
                if (accumulated + segLen >= targetTravel)
                {
                    float remain = Mathf.Max(0f, targetTravel - accumulated);
                    float t = segLen > 0.001f ? Mathf.Clamp01(remain / segLen) : 0f;
                    candidate = Vector3.Lerp(segStart, segEnd, t);
                    break;
                }
                accumulated += segLen;
                candidate = segEnd;
            }

            if (NavMesh.SamplePosition(candidate, out var hit, 2.5f, filter) &&
                IsInsideCombatZone(hit.position) &&
                HorizontalDistance(hit.position, transform.position) >= 2.0f)
            {
                destination = hit.position;
                return true;
            }

            destination = default;
            return false;
        }

        private IEnumerator Slash(bool whiffOnly = false)
        {
            if (!Target)
                yield break;
            if (!whiffOnly && HorizontalDistance(transform.position, Target.position) > _rangedMinDistance + 0.8f)
                yield break;

            _currentAttackMode = BossAttackMode.MeleeScythe;
            if (whiffOnly)
                TotalMeleeWhiffs++;
            else
                TotalMeleeAttacks++;
            Face(Target.position);

            bool isAttack1 = (_meleeSwingIndex++ % 2 == 0);
            string attackState = isAttack1 ? "Attack1" : "Attack2";
            int attackStateHash = Animator.StringToHash("Base Layer." + attackState);
            float windowStart = isAttack1 ? _attack1HitNormalizedTime : _attack2HitNormalizedTime;
            float windowEnd = Mathf.Max(windowStart + 0.08f, isAttack1 ? _attack1HitEndNormalizedTime : _attack2HitEndNormalizedTime);
            float windupFallbackTime = isAttack1 ? 0.55f : 0.85f;
            float activeFallbackDuration = isAttack1 ? 0.22f : 0.42f;
            float activeMaxDuration = isAttack1 ? 0.40f : 0.65f;
            PlayAnimation(attackState, 0.08f);

            float reach = _swordRange;
            float ringRadius = reach * 0.45f;
            Vector3 ringCenter = transform.position + transform.forward * (reach * 0.55f);
            DrawRing(ringCenter, ringRadius);
            CompanionHazard hazard = whiffOnly ? null : TrackImpact(ringCenter, ringRadius, 0f);

            float elapsed = 0f;
            bool enteredAttackState = false;
            while (elapsed < windupFallbackTime)
            {
                if (!Target)
                {
                    _warning.enabled = false;
                    EndCompanionHazard(hazard);
                    yield break;
                }

                Face(Target.position);
                ringCenter = transform.position + transform.forward * (reach * 0.55f);
                DrawRing(ringCenter, ringRadius);
                UpdateScytheHazard(hazard, ringCenter, transform.forward);

                if (_animator && _animator.isActiveAndEnabled)
                {
                    AnimatorStateInfo current = _animator.GetCurrentAnimatorStateInfo(0);
                    if (current.fullPathHash == attackStateHash)
                    {
                        enteredAttackState = true;
                        if (current.normalizedTime >= windowStart)
                            break;
                    }
                    else if (enteredAttackState)
                    {
                        break;
                    }
                }

                elapsed += Time.deltaTime;
                yield return null;
            }

            if (!Target)
            {
                _warning.enabled = false;
                EndCompanionHazard(hazard);
                yield break;
            }

            // Lock swing facing when the active hit window opens so the boss commits to its frontal scythe arc.
            Face(Target.position);
            Vector3 swingForward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            if (swingForward.sqrMagnitude < 0.0001f)
                swingForward = Vector3.forward;
            else
                swingForward.Normalize();

            ringCenter = transform.position + swingForward * (reach * 0.55f);
            UpdateScytheHazard(hazard, ringCenter, swingForward);
            _warning.enabled = false;
            RecordImpactAnimationSample(attackState);

            if (_impact)
            {
                _impact.transform.position = ringCenter;
                _impact.Play(true);
            }

            if (whiffOnly)
            {
                LastImpactDealtDamage = false;
                yield return new WaitForSeconds(0.20f);
                yield break;
            }

            bool hitKoi = false;
            bool hitRoi = false;
            _suppressAutoFacing = true;
            IsScytheHitWindowActive = true;
            ClearHitReactionLayer(immediate: true);

            float activeElapsed = 0f;
            bool hasAnimator = _animator && _animator.isActiveAndEnabled;
            while (activeElapsed < activeMaxDuration)
            {
                DamagePlayersInScytheArc(transform.position, swingForward, reach, _sword.WeaponDamage, ref hitKoi, ref hitRoi);

                activeElapsed += Time.deltaTime;
                if (hasAnimator)
                {
                    AnimatorStateInfo current = _animator.GetCurrentAnimatorStateInfo(0);
                    if (current.fullPathHash == attackStateHash)
                    {
                        if (current.normalizedTime >= windowEnd)
                            break;
                    }
                    else if (enteredAttackState || activeElapsed >= activeFallbackDuration)
                    {
                        break;
                    }
                }
                else if (activeElapsed >= activeFallbackDuration)
                {
                    break;
                }

                yield return null;
            }

            EndCompanionHazard(hazard);
            IsScytheHitWindowActive = false;
            _suppressAutoFacing = false;
            LastImpactDealtDamage = hitKoi || hitRoi;
            yield return new WaitForSeconds(0.22f);
        }

        private void RecordImpactAnimationSample(string fallbackStateName)
        {
            if (!_animator || !_animator.isActiveAndEnabled)
            {
                LastImpactAnimState = fallbackStateName;
                LastImpactNormalizedTime = 0f;
                return;
            }

            AnimatorStateInfo info = _animator.GetCurrentAnimatorStateInfo(0);
            if (info.IsName("Attack1"))
                LastImpactAnimState = "Attack1";
            else if (info.IsName("Attack2"))
                LastImpactAnimState = "Attack2";
            else if (info.IsName("Idle"))
                LastImpactAnimState = "Idle";
            else
                LastImpactAnimState = fallbackStateName;
            LastImpactNormalizedTime = info.normalizedTime;
        }

        private IEnumerator Backstep()
        {
            if (!Target)
                yield break;
            NavMeshQueryFilter filter = CreateBossNavFilter();
            Vector3 start = transform.position;
            Face(Target.position);
            Vector3 desired = start - transform.forward * _backstepDistance;
            if (!NavMesh.SamplePosition(desired, out var hit, 2.5f, filter) ||
                !IsInsideCombatZone(hit.position))
                yield break;
            if (NavMesh.Raycast(start, hit.position, out var edge, filter))
                hit = edge;

            _suppressAutoFacing = true;
            PlayAnimation("Jump", 0.08f);
            const int backstepGhosts = 3;
            int spawned = 0;
            for (float elapsed = 0f; elapsed < _backstepTime; elapsed += Time.deltaTime)
            {
                float progress = elapsed / _backstepTime;
                transform.position = Vector3.Lerp(start, hit.position, progress);
                if (spawned < backstepGhosts && progress >= spawned / (float)backstepGhosts)
                {
                    float colorT = backstepGhosts > 1 ? spawned / (float)(backstepGhosts - 1) : 0f;
                    ShowAfterimageAt(Vector3.zero, colorT, Mathf.Lerp(_sandevistanMinLifetime, _sandevistanMaxLifetime, colorT));
                    spawned++;
                }
                yield return null;
            }
            transform.position = hit.position;
            _suppressAutoFacing = false;
        }

        private IEnumerator PredictiveStrike()
        {
            if (!Target)
                yield break;
            Vector3 first = Target.position;
            yield return new WaitForSeconds(0.2f);
            if (!Target)
                yield break;
            Vector3 center = Target.position + Vector3.ClampMagnitude((Target.position - first) * 2f, 3f);
            center.y = _home.y;
            Face(center);
            PlayAnimation("Spellcast", 0.1f);
            float strikeRadius = Mathf.Min(_swordRange * 0.6f, 4.5f);
            DrawRing(center, strikeRadius);
            CompanionHazard hazard = TrackImpact(center, strikeRadius, _swordWarning);
            yield return new WaitForSeconds(_swordWarning);
            Impact(center, strikeRadius, false, false);
            EndCompanionHazard(hazard);
        }

        private IEnumerator Shockwave()
        {
            Vector3 center = transform.position;
            ClearHitReactionLayer(immediate: true);
            PlayAnimation("Roar", 0.12f);
            DrawRing(center, _shockwaveRange);
            CompanionHazard hazard = TrackImpact(center, _shockwaveRange, _shockwaveWarning);
            yield return new WaitForSeconds(_shockwaveWarning);
            Impact(center, _shockwaveRange, true, false);
            EndCompanionHazard(hazard);
        }

        private void Impact(Vector3 point, float radius, bool knockback, bool playAttackAnimation = true)
        {
            _warning.enabled = false;
            if (playAttackAnimation)
                PlayAnimation("Attack1", 0.1f);
            if (_impact)
            {
                _impact.transform.position = point;
                _impact.Play(true);
            }

            Vector3 bottom = point + Vector3.up * _scytheMinHeight;
            Vector3 top = point + Vector3.up * _scytheMaxHeight;
            LastImpactDealtDamage = DamagePlayers(bottom, top, radius, _sword.WeaponDamage, knockback);
        }

        private void UpdateScytheHazard(CompanionHazard hazard, Vector3 center, Vector3 forward)
        {
            if (hazard == null)
                return;
            hazard.Start = center + Vector3.up * _scytheMinHeight;
            hazard.End = center + Vector3.up * _scytheMaxHeight;
            hazard.Source = transform.position;
            hazard.Forward = forward;
        }

        private bool DamagePlayersInScytheArc(Vector3 bossPosition, Vector3 swingForward, float reach, float damage,
            ref bool hitKoi, ref bool hitRoi)
        {
            if (!_characters || (hitKoi && hitRoi))
                return false;

            float sweepRadius = reach * 0.45f;
            Vector3 sweepCenterXZ = bossPosition + swingForward * (reach * 0.55f);
            Vector3 capsuleBottom = sweepCenterXZ + Vector3.up * _scytheMinHeight;
            Vector3 capsuleTop = sweepCenterXZ + Vector3.up * _scytheMaxHeight;
            Vector3 losOrigin = bossPosition + Vector3.up * 1.8f;

            int count = Physics.OverlapCapsuleNonAlloc(capsuleBottom, capsuleTop, sweepRadius, _hits,
                _characters.BossTargetLayers, QueryTriggerInteraction.Ignore);
            bool dealtAny = false;

            for (int i = 0; i < count; i++)
            {
                var collider = _hits[i];
                if (!collider)
                    continue;
                var health = collider.GetComponentInParent<Health.Health>();
                if (!health || health.IsDead || !_characters.TryGetBossTarget(health, out bool isRoi))
                    continue;
                if (isRoi ? hitRoi : hitKoi)
                    continue;

                Vector3 targetFloor = GetTargetFloorPosition(health.transform);
                if (!IsInsideCombatZone(targetFloor))
                    continue;
                if (Mathf.Abs(targetFloor.y - bossPosition.y) > _arenaMaxHeightDiff)
                    continue;

                Vector3 targetCenter = collider.bounds.center;
                Vector3 toTargetFlat = new Vector3(targetCenter.x - bossPosition.x, 0f, targetCenter.z - bossPosition.z);
                if (toTargetFlat.sqrMagnitude > 0.0001f)
                {
                    float forwardDot = Vector3.Dot(toTargetFlat.normalized, swingForward);
                    if (forwardDot < _scytheArcMinDot)
                        continue;
                }

                Vector3 closestPoint = collider.ClosestPoint(new Vector3(bossPosition.x, targetCenter.y, bossPosition.z));
                float surfaceDist = HorizontalDistance(bossPosition, closestPoint);
                if (surfaceDist > reach)
                    continue;

                Vector3 toward = targetCenter - losOrigin;
                if (toward.sqrMagnitude > 0.001f &&
                    Physics.Raycast(losOrigin, toward.normalized, toward.magnitude, _obstacles, QueryTriggerInteraction.Ignore))
                    continue;

                if (isRoi)
                    hitRoi = true;
                else
                    hitKoi = true;

                health.ChangeHealth(-damage, _identity);
                dealtAny = true;
            }

            return dealtAny;
        }

        private void ClearHitReactionLayer(bool immediate = false)
        {
            if (!_animator || !_animator.isActiveAndEnabled || _animator.layerCount <= 1 || !_animator.HasState(1, HitLayerEmptyStateHash))
                return;

            if (immediate)
            {
                _animator.SetLayerWeight(1, 0f);
                _animator.Play(HitLayerEmptyStateHash, 1, 0f);
            }
            else
            {
                _animator.CrossFadeInFixedTime(HitLayerEmptyStateHash, 0.05f, 1, 0f);
            }
        }

        public bool TryPlayHitReaction()
        {
            if (!_health || _health.IsDead || !_animator || !_animator.isActiveAndEnabled)
                return false;

            if (IsScytheHitWindowActive)
                return false;

            if (Time.time - _lastHitReactionTime < 0.15f)
                return false;

            AnimatorStateInfo current = _animator.GetCurrentAnimatorStateInfo(0);
            int currentHash = current.fullPathHash;
            if (currentHash == BaseRoarStateHash || currentHash == BaseDeathStateHash)
                return false;

            bool inTransition = _animator.IsInTransition(0);
            int nextHash = inTransition ? _animator.GetNextAnimatorStateInfo(0).fullPathHash : 0;
            if (inTransition && (nextHash == BaseRoarStateHash || nextHash == BaseDeathStateHash))
                return false;

            if (_animator.layerCount > 1 && _animator.HasState(1, HitLayerHitStateHash))
            {
                _animator.SetLayerWeight(1, 1f);
                _animator.CrossFadeInFixedTime(HitLayerHitStateHash, 0.05f, 1, 0f);
                _lastHitReactionTime = Time.time;
                TotalHitReactions++;
                return true;
            }

            if (!_animator.HasState(0, BaseHitStateHash))
                return false;

            if (currentHash == BaseAttack1StateHash || currentHash == BaseAttack2StateHash)
                return false;

            if (inTransition && (nextHash == BaseAttack1StateHash || nextHash == BaseAttack2StateHash))
                return false;

            _animator.CrossFadeInFixedTime("Hit", 0.05f, 0, 0f);
            LastAnimationState = "Hit";
            _lastHitReactionTime = Time.time;
            TotalHitReactions++;
            return true;
        }

        private void PlayAnimation(string stateName, float fadeDuration = 0.1f)
        {
            if ((_health && _health.IsDead) || !_animator || !_animator.isActiveAndEnabled)
                return;
            if (_animator.HasState(0, Animator.StringToHash("Base Layer." + stateName)))
            {
                _animator.CrossFadeInFixedTime(stateName, fadeDuration, 0);
                LastAnimationState = stateName;
            }
        }

        private bool DamagePlayers(Vector3 start, Vector3 end, float radius, float damage, bool knockback)
        {
            if (!_characters)
                return false;
            int count = Physics.OverlapCapsuleNonAlloc(start, end, radius, _hits, _characters.BossTargetLayers,
                QueryTriggerInteraction.Ignore);
            bool hitKoi = false;
            bool hitRoi = false;
            for (int i = 0; i < count; i++)
            {
                var collider = _hits[i];
                var health = collider.GetComponentInParent<Health.Health>();
                if (!health || health.IsDead || !_characters.TryGetBossTarget(health, out bool isRoi))
                    continue;
                if (isRoi ? hitRoi : hitKoi)
                    continue;
                if (!IsInsideCombatZone(GetTargetFloorPosition(health.transform)))
                    continue;
                Vector3 toward = collider.bounds.center - start;
                if (Physics.Raycast(start, toward.normalized, toward.magnitude, _obstacles, QueryTriggerInteraction.Ignore))
                    continue;

                if (isRoi)
                    hitRoi = true;
                else
                    hitKoi = true;

                health.ChangeHealth(-damage, _identity);
                if (knockback && !health.IsDead && collider.attachedRigidbody is { isKinematic: false } body)
                {
                    Vector3 away = Vector3.ProjectOnPlane(toward, Vector3.up).normalized;
                    body.AddForce((away + Vector3.up * 0.2f) * _knockback, ForceMode.VelocityChange);
                }
            }
            return hitKoi || hitRoi;
        }

        private void Face(Vector3 point)
        {
            Vector3 direction = Vector3.ProjectOnPlane(point - transform.position, Vector3.up);
            if (direction.sqrMagnitude > 0.0001f)
                transform.rotation = Quaternion.LookRotation(direction);
        }

        private void RotateTowardsTarget(float maxDegreesDelta)
        {
            if (!Target)
                return;
            Vector3 direction = Vector3.ProjectOnPlane(Target.position - transform.position, Vector3.up);
            if (direction.sqrMagnitude > 0.0001f)
            {
                Quaternion desired = Quaternion.LookRotation(direction);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, desired, maxDegreesDelta);
            }
        }

        private void DrawLine(Vector3 start, Vector3 end)
        {
            _warning.loop = false;
            _warning.positionCount = 2;
            _warning.SetPosition(0, start);
            _warning.SetPosition(1, end);
            _warning.enabled = true;
        }

        private void DrawRing(Vector3 center, float radius)
        {
            _warning.loop = true;
            _warning.positionCount = RingSegments;
            for (int i = 0; i < RingSegments; i++)
            {
                float angle = i * Mathf.PI * 2f / RingSegments;
                _warning.SetPosition(i, center + new Vector3(Mathf.Cos(angle) * radius, 0.13f, Mathf.Sin(angle) * radius));
            }
            _warning.enabled = true;
        }

        private void SpawnSandevistanTrail(Vector3 departure, Vector3 destination, int count)
        {
            if (_afterimageGroups.Count == 0 || !CaptureCurrentPoseBuffers())
                return;

            int ghostCount = Mathf.Clamp(count, 1, _ghosts.Length);
            Vector3 delta = destination - departure;
            for (int i = 0; i < ghostCount; i++)
            {
                float t = ghostCount > 1 ? i / (float)(ghostCount - 1) : 0f;
                // Place ghosts along the departure-to-arrival arc (0% to 75%) so the trail reads like Sandevistan motion.
                Vector3 worldOffset = delta * (t * 0.75f);
                float lifetime = Mathf.Lerp(_sandevistanMinLifetime, _sandevistanMaxLifetime, t);
                SpawnGhostFromCapturedBuffers(worldOffset, t, lifetime);
            }
        }

        private void ShowAfterimageAt(Vector3 worldPositionOffset, float colorProgress, float lifetime)
        {
            if (_afterimageGroups.Count == 0 || _ghosts.Length == 0)
                return;
            if (!CaptureCurrentPoseBuffers())
                return;
            SpawnGhostFromCapturedBuffers(worldPositionOffset, colorProgress, lifetime);
        }

        private bool CaptureCurrentPoseBuffers()
        {
            if (!_bakeScratchMesh || _afterimageGroups.Count == 0 || _combinedSubmeshTriangles == null)
                return false;

            _combinedVertices.Clear();
            _combinedNormals.Clear();
            _combinedUvs.Clear();

            // Pure rigid inverse of boss root (scale = 1) so baked vertices retain exact world scale (e.g. boss scale 3).
            Matrix4x4 worldToGhost = Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one).inverse;

            for (int g = 0; g < _afterimageGroups.Count; g++)
            {
                var group = _afterimageGroups[g];
                var groupTris = _combinedSubmeshTriangles[g];
                groupTris.Clear();

                for (int e = 0; e < group.Entries.Count; e++)
                {
                    var entry = group.Entries[e];
                    Mesh sourceMesh;
                    Matrix4x4 sourceToWorld;

                    if (entry.Skinned)
                    {
                        var smr = entry.Skinned;
                        if (!smr.enabled || !smr.gameObject.activeInHierarchy || !smr.sharedMesh)
                            continue;
                        // BakeMesh(..., false) preserves world-scaled bone poses (e.g. boss scale 3) relative to smr's position & rotation.
                        smr.BakeMesh(_bakeScratchMesh, false);
                        sourceMesh = _bakeScratchMesh;
                        sourceToWorld = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);
                    }
                    else if (entry.StaticRenderer && entry.StaticFilter)
                    {
                        var mr = entry.StaticRenderer;
                        if (!mr.enabled || !mr.gameObject.activeInHierarchy || !entry.StaticFilter.sharedMesh)
                            continue;
                        sourceMesh = entry.StaticFilter.sharedMesh;
                        sourceToWorld = mr.transform.localToWorldMatrix;
                    }
                    else
                    {
                        continue;
                    }

                    if (entry.SubmeshIndex >= sourceMesh.subMeshCount)
                        continue;

                    _scratchVertices.Clear();
                    _scratchNormals.Clear();
                    _scratchUvs.Clear();
                    _scratchTriangles.Clear();

                    sourceMesh.GetVertices(_scratchVertices);
                    int vertCount = _scratchVertices.Count;
                    if (vertCount == 0)
                        continue;

                    sourceMesh.GetNormals(_scratchNormals);
                    sourceMesh.GetUVs(0, _scratchUvs);
                    sourceMesh.GetTriangles(_scratchTriangles, entry.SubmeshIndex);
                    if (_scratchTriangles.Count == 0)
                        continue;

                    bool hasNormals = _scratchNormals.Count == vertCount;
                    bool hasUvs = _scratchUvs.Count == vertCount;
                    Matrix4x4 localToGhost = worldToGhost * sourceToWorld;

                    int baseVertex = _combinedVertices.Count;
                    for (int v = 0; v < vertCount; v++)
                    {
                        _combinedVertices.Add(localToGhost.MultiplyPoint3x4(_scratchVertices[v]));
                        Vector3 n = hasNormals ? localToGhost.MultiplyVector(_scratchNormals[v]) : Vector3.up;
                        float magSq = n.sqrMagnitude;
                        _combinedNormals.Add(magSq > 0.00001f ? n / Mathf.Sqrt(magSq) : Vector3.up);
                        _combinedUvs.Add(hasUvs ? _scratchUvs[v] : Vector2.zero);
                    }

                    for (int t = 0; t < _scratchTriangles.Count; t++)
                        groupTris.Add(_scratchTriangles[t] + baseVertex);
                }
            }

            return _combinedVertices.Count > 0;
        }

        private void SpawnGhostFromCapturedBuffers(Vector3 worldPositionOffset, float colorProgress, float lifetime)
        {
            if (_ghosts.Length == 0)
                return;

            var ghost = _ghosts[_nextGhost];
            if (ghost == null || !ghost.Renderer || !ghost.Mesh)
                return;

            _nextGhost = (_nextGhost + 1) % _ghosts.Length;
            var target = ghost.Renderer.transform;
            target.SetPositionAndRotation(transform.position + worldPositionOffset, transform.rotation);
            Vector3 parentScale = target.parent ? target.parent.lossyScale : Vector3.one;
            target.localScale = new Vector3(
                Mathf.Abs(parentScale.x) > 0.0001f ? 1f / parentScale.x : 1f,
                Mathf.Abs(parentScale.y) > 0.0001f ? 1f / parentScale.y : 1f,
                Mathf.Abs(parentScale.z) > 0.0001f ? 1f / parentScale.z : 1f);

            var mesh = ghost.Mesh;
            mesh.Clear(false);
            mesh.indexFormat = _combinedVertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(_combinedVertices);
            mesh.SetNormals(_combinedNormals);
            mesh.SetUVs(0, _combinedUvs);
            mesh.subMeshCount = _afterimageGroups.Count;
            for (int g = 0; g < _afterimageGroups.Count; g++)
                mesh.SetTriangles(_combinedSubmeshTriangles[g], g, false);
            mesh.RecalculateBounds();

            // Sandevistan chromatic shift: electric cyan -> cobalt blue -> neon violet.
            Color baseStart = new Color(0.18f, 0.90f, 1.0f, 0.68f);
            Color baseMid = new Color(0.36f, 0.48f, 1.0f, 0.64f);
            Color baseEnd = new Color(0.80f, 0.26f, 1.0f, 0.60f);
            Color rimStart = new Color(0.28f, 1.0f, 1.0f, 1.0f);
            Color rimEnd = new Color(0.95f, 0.30f, 1.0f, 1.0f);

            ghost.BaseColor = colorProgress < 0.5f
                ? Color.Lerp(baseStart, baseMid, colorProgress * 2f)
                : Color.Lerp(baseMid, baseEnd, (colorProgress - 0.5f) * 2f);
            ghost.RimColor = Color.Lerp(rimStart, rimEnd, colorProgress);
            ghost.SpawnTime = Time.time;
            ghost.Duration = Mathf.Max(0.05f, lifetime);

            _ghostProperties.Clear();
            if (_usesSandevistanShader)
            {
                _ghostProperties.SetColor(AfterimageBaseColor, ghost.BaseColor);
                _ghostProperties.SetColor(AfterimageRimColor, ghost.RimColor);
                _ghostProperties.SetFloat(AfterimageAlpha, 1f);
            }
            else
            {
                _ghostProperties.SetFloat(DitherAlpha, 1f);
            }
            ghost.Renderer.SetPropertyBlock(_ghostProperties);
            ghost.Renderer.enabled = true;
            TotalAfterimagesSpawned++;
        }
    }
}
