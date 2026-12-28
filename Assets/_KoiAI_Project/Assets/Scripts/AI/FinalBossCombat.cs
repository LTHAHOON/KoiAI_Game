using System.Collections;
using KoiAI.Core;
using KoiAI.Item;
using KoiAI.Player;
using UnityEngine;
using UnityEngine.AI;

namespace KoiAI.AI
{
    public sealed class FinalBossCombat : MonoBehaviour
    {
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
        [SerializeField] private WeaponData _sword;
        [SerializeField] private ProjectileData _bullet;
        [SerializeField] private ProjectileData _blade;
        [SerializeField] private LayerMask _obstacles;
        [SerializeField, Min(1)] private float _gunRange = 24;
        [SerializeField, Min(1)] private float _teleportRange = 20;
        [SerializeField, Min(0.5f)] private float _swordRange = 3;
        [SerializeField, Min(1)] private float _shockwaveRange = 6;
        [SerializeField, Min(0)] private float _knockback = 7;
        [SerializeField, Min(0.25f)] private float _gunWarning = 0.65f;
        [SerializeField, Min(0.25f)] private float _swordWarning = 0.8f;
        [SerializeField, Min(0.25f)] private float _teleportWarning = 0.5f;
        [SerializeField, Min(0.25f)] private float _shockwaveWarning = 1.4f;
        [SerializeField, Min(0.15f)] private float _shotInterval = 0.22f;
        [SerializeField, Min(0.25f)] private float _recovery = 1.05f;
        [SerializeField, Min(1)] private float _backstepDistance = 5;
        [SerializeField, Min(0.15f)] private float _backstepTime = 0.4f;
        [SerializeField, Min(1)] private float _bulletSpeed = 23;
        [SerializeField, Min(1)] private float _bladeSpeed = 11;
        [SerializeField, Range(1, 6)] private int _gunShots = 3;
        [SerializeField, Range(1, 6)] private int _bladeCount = 1;
        [SerializeField, Range(1, 2)] private int _swordCombo = 2;
        [SerializeField, Range(2, 3)] private int _afterimageHops = 3;

        private static readonly int DitherAlpha = Shader.PropertyToID("_Dither_Alpha");
        private const int RingSegments = 40;
        private const int GhostCount = 3;
        private readonly Ghost[] _ghosts = new Ghost[GhostCount];
        private readonly LineRenderer[] _shots = new LineRenderer[6];
        private readonly Collider[] _hits = new Collider[24];
        private MaterialPropertyBlock _ghostProperties;
        private CharacterSwitchController _characters;
        private Coroutine _fight;
        private Vector3 _home;
        private int _nextGhost;
        private bool _phaseTwo;
        private int _generation;

        private sealed class Ghost
        {
            public Mesh Mesh;
            public MeshRenderer Renderer;
            public float Expires;
        }

        public Health.Health Health => _health;

        public void EndFight()
        {
            StopFight();
            _visual.gameObject.SetActive(false);
        }

        private void Awake()
        {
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
            if (_afterimageSource && _afterimageMaterial && _afterimageMaterial.HasProperty(DitherAlpha))
            {
                for (int i = 0; i < _ghosts.Length; i++)
                {
                    var ghost = new GameObject("Boss Afterimage");
                    ghost.transform.SetParent(transform.parent, false);
                    var mesh = new Mesh { name = "Boss Afterimage Pose" };
                    ghost.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var renderer = ghost.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = _afterimageMaterial;
                    renderer.enabled = false;
                    _ghosts[i] = new Ghost { Mesh = mesh, Renderer = renderer };
                }
            }
            StopFight();
            _visual.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            foreach (var ghost in _ghosts)
            {
                if (ghost != null)
                {
                    Destroy(ghost.Mesh);
                    if (ghost.Renderer)
                        Destroy(ghost.Renderer.gameObject);
                }
            }
        }

        private void Update()
        {
            foreach (var ghost in _ghosts)
            {
                if (ghost == null || !ghost.Renderer.enabled)
                    continue;
                float remaining = ghost.Expires - Time.time;
                ghost.Renderer.enabled = remaining > 0;
                _ghostProperties.SetFloat(DitherAlpha, Mathf.Clamp01(remaining / 0.6f));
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
            if (_enhancedWeapon)
                _enhancedWeapon.enabled = false;
            foreach (var renderer in _weaponRenderers)
                renderer.enabled = true;
            _visual.gameObject.SetActive(true);
        }

        public void StartFight(CharacterSwitchController characters)
        {
            _characters = characters;
            _hurtbox.enabled = true;
            _fight = StartCoroutine(Fight());
        }

        public void StopFight()
        {
            ++_generation;
            if (_fight != null)
                StopCoroutine(_fight);
            _fight = null;
            _warning.enabled = false;
            _hurtbox.enabled = false;
            foreach (var shot in _shots)
            {
                if (shot)
                    shot.enabled = false;
            }
            foreach (var ghost in _ghosts)
            {
                if (ghost != null)
                    ghost.Renderer.enabled = false;
            }
            if (_impact)
                _impact.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        private Transform Target => _characters.CurrentPlayerTransform;

        private IEnumerator Fight()
        {
            int phaseOneStep = 0;
            int phaseTwoStep = 0;
            while (true)
            {
                if (!_phaseTwo && _health.CurrentHealthRatio <= 0.5f)
                {
                    _phaseTwo = true;
                    yield return Shockwave();
                    if (_enhancedWeapon)
                        _enhancedWeapon.enabled = true;
                    yield return new WaitForSeconds(_recovery);
                }
                if (!_phaseTwo)
                {
                    switch (phaseOneStep)
                    {
                        case 0: yield return Gun(_gunShots); break;
                        case 1: yield return TeleportNear(2.6f, false); break;
                        default: yield return Slash(); break;
                    }
                    phaseOneStep = (phaseOneStep + 1) % 3;
                }
                else
                {
                    switch (phaseTwoStep)
                    {
                        case 0:
                            yield return TeleportNear(2.6f, false);
                            for (int i = 0; i < _swordCombo; i++)
                                yield return Slash();
                            yield return Backstep();
                            yield return Gun(_gunShots);
                            break;
                        case 1:
                            yield return Volley(_blade, _bladeCount, _bladeSpeed, 0.65f);
                            yield return PredictiveStrike();
                            break;
                        case 2:
                            yield return Gun(Mathf.Min(2, _gunShots));
                            yield return TeleportNear(2.6f, false);
                            yield return Slash();
                            break;
                        default:
                            for (int i = 0; i < _afterimageHops; i++)
                                yield return TeleportNear(i == _afterimageHops - 1 ? 2.6f : 5, true);
                            yield return Slash();
                            break;
                    }
                    phaseTwoStep = (phaseTwoStep + 1) % 4;
                }

                yield return new WaitForSeconds(_recovery);
            }
        }

        private IEnumerator Gun(int count)
        {
            if (Vector3.Distance(transform.position, Target.position) <= _gunRange)
                yield return Volley(_bullet, count, _bulletSpeed, 0.32f);
        }

        private IEnumerator Volley(ProjectileData projectile, int count, float speed, float radius)
        {
            Face(Target.position);
            Vector3 origin = projectile == _bullet
                ? _hurtbox.bounds.center + Vector3.up * 0.7f
                : transform.position + Vector3.up * 1.25f;
            Vector3 aim = Target.position;
            Vector3 direction = (aim - origin).normalized;
            DrawLine(origin, origin + direction * _gunRange);
            yield return new WaitForSeconds(_gunWarning);

            for (int i = 0; i < count; i++)
            {
                // Each burst travels along its telegraphed line.
                StartCoroutine(TravelShot(origin, direction, projectile, speed, radius, _generation, _shots[i]));
                if (i + 1 < count)
                    yield return new WaitForSeconds(_shotInterval);
            }
            _warning.enabled = false;
            // Finish the last projectile before another attack can begin.
            yield return new WaitForSeconds(_gunRange / speed);
        }

        private IEnumerator TravelShot(Vector3 origin, Vector3 direction, ProjectileData projectile, float speed,
            float radius, int generation, LineRenderer trail)
        {
            float travelled = 0;
            float range = _gunRange;
            if (Physics.Raycast(origin, direction, out var wall, range, _obstacles, QueryTriggerInteraction.Ignore))
                range = wall.distance;

            trail.startWidth = trail.endWidth = radius * 0.85f;
            trail.startColor = trail.endColor = projectile == _blade ? new Color(0.25f, 0.9f, 1f) : Color.yellow;
            while (generation == _generation && travelled < range)
            {
                yield return null;
                if (generation != _generation)
                    yield break;
                float next = Mathf.Min(range, travelled + Time.deltaTime * speed);
                Vector3 start = origin + direction * travelled;
                Vector3 end = origin + direction * next;
                trail.SetPosition(0, origin + direction * Mathf.Max(0, next - 0.9f));
                trail.SetPosition(1, end);
                trail.enabled = true;
                if (DamagePlayers(start, end, radius, projectile.Damage, false))
                    break;
                travelled = next;
            }
            trail.enabled = false;
        }

        private IEnumerator TeleportNear(float distance, bool afterimage)
        {
            Vector3 target = Target.position;
            target.y = _home.y;
            if (Vector3.Distance(_home, target) > _teleportRange)
                yield break;
            if (!TryGetTeleportDestination(target, distance, out var destination))
                yield break;

            DrawRing(destination, 1.15f);
            yield return new WaitForSeconds(_teleportWarning);
            if (afterimage)
                ShowAfterimage();
            transform.position = destination;
            Face(Target.position);
            _warning.enabled = false;
        }

        private bool TryGetTeleportDestination(Vector3 target, float distance, out Vector3 destination)
        {
            Vector3 forward = Vector3.ProjectOnPlane(Target.forward, Vector3.up).normalized;
            float angle = Random.Range(-180f, 180f);
            for (int i = 0; i < 6; i++)
            {
                Vector3 side = Quaternion.Euler(0, angle + i * 60f, 0) * forward;
                Vector3 desired = target - side * distance;
                if (!NavMesh.SamplePosition(desired, out var hit, 1.5f, NavMesh.AllAreas))
                    continue;
                if (Mathf.Abs(hit.position.y - _home.y) > 0.7f ||
                    Vector3.Distance(hit.position, transform.position) < 1.5f ||
                    Vector3.Distance(hit.position, target) < 1.7f)
                    continue;
                destination = hit.position;
                return true;
            }
            destination = default;
            return false;
        }

        private IEnumerator Slash()
        {
            if (Vector3.Distance(transform.position, Target.position) > _swordRange + 1f)
                yield break;

            Face(Target.position);
            Vector3 center = transform.position + transform.forward * (_swordRange * 0.52f);
            float radius = _swordRange * 0.56f;
            DrawRing(center, radius);
            yield return new WaitForSeconds(_swordWarning);
            Impact(center, radius, false);
        }

        private IEnumerator Backstep()
        {
            Vector3 start = transform.position;
            Face(Target.position);
            Vector3 desired = start - transform.forward * _backstepDistance;
            if (!NavMesh.SamplePosition(desired, out var hit, 2f, NavMesh.AllAreas) ||
                Mathf.Abs(hit.position.y - _home.y) > 1f)
                yield break;
            if (NavMesh.Raycast(start, hit.position, out var edge, NavMesh.AllAreas))
                hit = edge;

            for (float elapsed = 0f; elapsed < _backstepTime; elapsed += Time.deltaTime)
            {
                transform.position = Vector3.Lerp(start, hit.position, elapsed / _backstepTime);
                yield return null;
            }
            transform.position = hit.position;
        }

        private IEnumerator PredictiveStrike()
        {
            Vector3 first = Target.position;
            yield return new WaitForSeconds(0.2f);
            Vector3 center = Target.position + Vector3.ClampMagnitude((Target.position - first) * 2f, 3f);
            center.y = _home.y;
            DrawRing(center, _swordRange);
            yield return new WaitForSeconds(_swordWarning);
            Impact(center, _swordRange, false);
        }

        private IEnumerator Shockwave()
        {
            Vector3 center = transform.position;
            DrawRing(center, _shockwaveRange);
            yield return new WaitForSeconds(_shockwaveWarning);
            Impact(center, _shockwaveRange, true);
        }

        private void Impact(Vector3 point, float radius, bool knockback)
        {
            _warning.enabled = false;
            if (_animator && _animator.HasState(0, Animator.StringToHash("Base Layer.Attack")))
                _animator.CrossFadeInFixedTime("Attack", 0.1f, 0);
            if (_impact)
            {
                _impact.transform.position = point;
                _impact.Play(true);
            }

            Vector3 center = point + Vector3.up * 0.55f;
            DamagePlayers(center, center, radius, _sword.WeaponDamage, knockback);
        }

        private bool DamagePlayers(Vector3 start, Vector3 end, float radius, float damage, bool knockback)
        {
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
            if (direction.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.LookRotation(direction);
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

        private void ShowAfterimage()
        {
            var ghost = _ghosts[_nextGhost];
            if (ghost == null)
                return;

            _nextGhost = (_nextGhost + 1) % _ghosts.Length;
            var source = _afterimageSource.transform;
            var target = ghost.Renderer.transform;
            target.SetPositionAndRotation(source.position, source.rotation);
            target.localScale = source.lossyScale;
            _afterimageSource.BakeMesh(ghost.Mesh);
            _ghostProperties.SetFloat(DitherAlpha, 1f);
            ghost.Renderer.SetPropertyBlock(_ghostProperties);
            ghost.Expires = Time.time + 0.6f;
            ghost.Renderer.enabled = true;
        }
    }
}
