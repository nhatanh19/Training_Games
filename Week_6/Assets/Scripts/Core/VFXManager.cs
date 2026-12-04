using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;

public class VFXManager : MonoBehaviour
{
    private static VFXManager _instance;

    public static VFXManager Instance
    {
        get
        {
            if (_instance == null)
            {
                _instance = FindObjectOfType<VFXManager>();
            }
            return _instance;
        }
    }

    [Header("VFX Prefabs (Assigned in Editor)")]
    [SerializeField] private ParticleSystem dustPrefab;
    [SerializeField] private ParticleSystem hitSparkPrefab;
    [SerializeField] private ParticleSystem confettiPrefab;

    [Header("Burst & Anchors")]
    [SerializeField] private Transform confettiAnchor;
    [SerializeField] private bool emitWhenEmissionDisabled = true;
    [SerializeField, Min(0)] private int dustBurstCount = 12;
    [SerializeField, Min(0)] private int hitBurstCount = 16;
    [SerializeField, Min(0)] private int confettiBurstCount = 50;

    private ObjectPool<ParticleSystem> _dustPool;
    private ObjectPool<ParticleSystem> _hitSparkPool;
    private ObjectPool<ParticleSystem> _confettiPool;
    private ParticleSystem _exhaustTrailEmitter;
    private readonly Dictionary<ParticleSystem, ObjectPool<ParticleSystem>> _activeEffects =
        new Dictionary<ParticleSystem, ObjectPool<ParticleSystem>>();

    private bool _initialized;

    private void Awake()
    {
        if (_instance == null)
        {
            _instance = this;
        }
        else if (_instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Initialize();
    }

    public void Initialize()
    {
        if (_initialized) return;
        _initialized = true;

        _dustPool = CreatePool(dustPrefab, 10, 32);
        _hitSparkPool = CreatePool(hitSparkPrefab, 5, 20);
        _confettiPool = CreatePool(confettiPrefab, 4, 12);
        EnsureExhaustTrailEmitter();
    }

    private ObjectPool<ParticleSystem> CreatePool(ParticleSystem prefab, int defaultCap, int maxSize)
    {
        if (prefab == null) return null;
        return new ObjectPool<ParticleSystem>(
            createFunc: () => Instantiate(prefab, transform),
            actionOnGet: ps => ps.gameObject.SetActive(true),
            actionOnRelease: ps => ps.gameObject.SetActive(false),
            actionOnDestroy: ps => Destroy(ps.gameObject),
            collectionCheck: false,
            defaultCapacity: defaultCap,
            maxSize: maxSize
        );
    }

    private void EnsureExhaustTrailEmitter()
    {
        if (_exhaustTrailEmitter != null || dustPrefab == null) return;

        _exhaustTrailEmitter = Instantiate(dustPrefab, transform);
        _exhaustTrailEmitter.name = "ExhaustTrailEmitter";
        var main = _exhaustTrailEmitter.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 256;

        var emission = _exhaustTrailEmitter.emission;
        emission.enabled = false;

        ParticleSystemRenderer r = _exhaustTrailEmitter.GetComponent<ParticleSystemRenderer>();
        if (r != null) r.sortingOrder = 38;

        _exhaustTrailEmitter.gameObject.SetActive(true);
    }

    public void PlayDust(Vector3 position, Quaternion rotation)
    {
        PlayFromPool(_dustPool, new Vector3(position.x, position.y, -1f), rotation, dustBurstCount, 38);
    }

    public void PlayExhaustPuff(Vector3 position, Vector3 backwardDirection, int burstCount = 3)
    {
        Initialize();
        EnsureExhaustTrailEmitter();
        if (_exhaustTrailEmitter == null) return;

        if (!_exhaustTrailEmitter.gameObject.activeSelf)
        {
            _exhaustTrailEmitter.gameObject.SetActive(true);
        }

        Vector3 dir = backwardDirection.sqrMagnitude > 0.0001f ? backwardDirection.normalized : Vector3.down;
        _exhaustTrailEmitter.transform.position = new Vector3(position.x, position.y, -1f);
        _exhaustTrailEmitter.transform.rotation = Quaternion.LookRotation(dir, Vector3.back);

        if (!_exhaustTrailEmitter.isPlaying)
        {
            _exhaustTrailEmitter.Play();
        }
        _exhaustTrailEmitter.Emit(Mathf.Max(1, burstCount));
    }

    public void PlayHitSpark(Vector3 position)
    {
        PlayFromPool(_hitSparkPool, new Vector3(position.x, position.y, -1f), Quaternion.identity, hitBurstCount, 100);
    }

    public void PlayConfetti(Vector3? position = null)
    {
        if (position.HasValue)
        {
            Quaternion rot = Quaternion.LookRotation(Vector3.up, Vector3.back);
            PlayFromPool(_confettiPool, position.Value, rot, confettiBurstCount, 100);
            return;
        }

        // Triple party confetti volley: left & right cannons upward + center shower downward
        Vector3 leftOrigin = new Vector3(-2.7f, -1.2f, -1f);
        Vector3 rightOrigin = new Vector3(2.7f, -1.2f, -1f);
        Vector3 topOrigin = confettiAnchor != null ? confettiAnchor.position : new Vector3(0f, 5.5f, -1f);

        PlayFromPool(_confettiPool, leftOrigin, Quaternion.LookRotation(new Vector3(0.45f, 1f, 0f).normalized, Vector3.back), confettiBurstCount, 100);
        PlayFromPool(_confettiPool, rightOrigin, Quaternion.LookRotation(new Vector3(-0.45f, 1f, 0f).normalized, Vector3.back), confettiBurstCount, 100);
        PlayFromPool(_confettiPool, topOrigin, Quaternion.LookRotation(Vector3.down, Vector3.back), confettiBurstCount, 100);
    }

    private void PlayFromPool(ObjectPool<ParticleSystem> pool, Vector3 spawnPos, Quaternion rotation, int burstCount, int sortingOrder)
    {
        if (pool == null) return;
        ParticleSystem ps = pool.Get();
        if (ps == null) return;

        ps.transform.position = spawnPos;
        ps.transform.rotation = rotation;
        ParticleSystemRenderer r = ps.GetComponent<ParticleSystemRenderer>();
        if (r != null) r.sortingOrder = sortingOrder;

        ps.Play();
        if (emitWhenEmissionDisabled && !ps.emission.enabled)
        {
            ps.Emit(Mathf.Max(0, burstCount));
        }

        _activeEffects[ps] = pool;
        StartCoroutine(ReleaseRoutine(ps, pool, ps.main.duration + ps.main.startLifetime.constantMax));
    }

    public void ClearLevelEffects()
    {
        StopAllCoroutines();
        foreach (var effect in _activeEffects)
        {
            if (effect.Key == null) continue;
            effect.Key.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            effect.Value.Release(effect.Key);
        }
        _activeEffects.Clear();

        if (_exhaustTrailEmitter != null)
        {
            _exhaustTrailEmitter.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }

    private IEnumerator ReleaseRoutine(ParticleSystem ps, ObjectPool<ParticleSystem> pool, float delay)
    {
        yield return new WaitForSecondsRealtime(delay);
        if (ps != null && _activeEffects.Remove(ps))
        {
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            pool.Release(ps);
        }
    }
}
