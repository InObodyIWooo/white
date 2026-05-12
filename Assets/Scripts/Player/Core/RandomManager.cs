using System;
using System.Collections.Generic;
using UnityEngine;

public enum RandomStream
{
    Default = 0,
    Combat = 1,
    Loot = 2,
    Trait = 3,
    Fx = 4
}

public sealed class RandomManager : MonoBehaviour
{
    [Header("Seed")]
    [SerializeField] private bool randomSeedOnAwake = true;
    [SerializeField] private int runSeed = 1;
    [SerializeField] private bool persistentAcrossScenes = true;

    public static RandomManager Instance => _instance;
    public static int RunSeed => _instance != null ? _instance.runSeed : 0;

    private static RandomManager _instance;
    private readonly Dictionary<RandomStream, System.Random> _streams = new();

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
        if (persistentAcrossScenes)
            DontDestroyOnLoad(gameObject);

        if (randomSeedOnAwake)
            runSeed = UnityEngine.Random.Range(int.MinValue, int.MaxValue);

        RebuildStreams();
    }

    public void SetRunSeed(int seed)
    {
        runSeed = seed;
        RebuildStreams();
    }

    public static int RangeInt(int minInclusive, int maxExclusive, RandomStream stream = RandomStream.Default)
    {
        if (maxExclusive <= minInclusive)
            return minInclusive;

        if (_instance == null)
            return UnityEngine.Random.Range(minInclusive, maxExclusive);

        return _instance.NextInt(minInclusive, maxExclusive, stream);
    }

    public static float RangeFloat(float minInclusive, float maxInclusive, RandomStream stream = RandomStream.Default)
    {
        if (maxInclusive <= minInclusive)
            return minInclusive;

        if (_instance == null)
            return UnityEngine.Random.Range(minInclusive, maxInclusive);

        return _instance.NextFloat(minInclusive, maxInclusive, stream);
    }

    public static bool Chance(float probability01, RandomStream stream = RandomStream.Default)
    {
        if (probability01 <= 0f)
            return false;
        if (probability01 >= 1f)
            return true;

        return RangeFloat(0f, 1f, stream) < probability01;
    }

    private void RebuildStreams()
    {
        _streams.Clear();
        Array values = Enum.GetValues(typeof(RandomStream));
        for (int i = 0; i < values.Length; i++)
        {
            RandomStream stream = (RandomStream)values.GetValue(i);
            _streams[stream] = new System.Random(HashSeed(runSeed, (int)stream));
        }
    }

    private int NextInt(int minInclusive, int maxExclusive, RandomStream stream)
    {
        return GetStream(stream).Next(minInclusive, maxExclusive);
    }

    private float NextFloat(float minInclusive, float maxInclusive, RandomStream stream)
    {
        double t = GetStream(stream).NextDouble();
        return (float)(minInclusive + (maxInclusive - minInclusive) * t);
    }

    private System.Random GetStream(RandomStream stream)
    {
        if (_streams.TryGetValue(stream, out System.Random rng))
            return rng;

        rng = new System.Random(HashSeed(runSeed, (int)stream));
        _streams[stream] = rng;
        return rng;
    }

    private static int HashSeed(int seed, int streamId)
    {
        unchecked
        {
            const int GoldenRatioBits = unchecked((int)0x9E3779B9u);
            int x = seed;
            x = (x * 397) ^ (streamId + GoldenRatioBits);
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            if (x == 0) x = 1;
            return x;
        }
    }
}
