using System.Globalization;

namespace RustyWorlds.Residents;

/// <summary>
/// Stateless per-candidate keyed draw primitives.
/// Every choice is scored independently from <c>(seed, personId, part, candidateKey)</c> —
/// never from a shared sequential RNG stream or list-index modulo — so inserting a resident
/// anywhere in a place file changes nobody else, and adding a candidate (such as a new hat)
/// changes only persons whose newly scored candidate beats their previous winner.
/// </summary>
public static class KeyedDraw
{
    private const ulong FnvOffsetBasis = 14695981039346656037UL;
    private const ulong FnvPrime = 1099511628211UL;
    private const double InvTwoPow53 = 1.0 / (1UL << 53);

    /// <summary>
    /// Deterministic 64-bit hash over <c>(seed, personId, part, candidateKey)</c>.
    /// Uses length and delimiter separation so adjacent strings never alias.
    /// </summary>
    /// <param name="seed">Place or world seed.</param>
    /// <param name="personId">Stable resident identifier.</param>
    /// <param name="part">Attribute or draw slot name (for example <c>"hat"</c> or <c>"eyes"</c>).</param>
    /// <param name="candidateKey">Candidate key being scored.</param>
    /// <returns>A deterministic 64-bit unsigned hash value.</returns>
    public static ulong Hash(ulong seed, string personId, string part, string candidateKey)
    {
        ArgumentNullException.ThrowIfNull(personId);
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(candidateKey);

        ulong h = FnvOffsetBasis ^ (seed * 0x9E3779B97F4A7C15UL);
        h = MixString(h, personId);
        h = MixString(h, part);
        h = MixString(h, candidateKey);
        return Finalize(h);
    }

    /// <summary>Maps <see cref="Hash"/> strictly into the open unit interval <c>(0, 1)</c>.</summary>
    /// <param name="seed">Place or world seed.</param>
    /// <param name="personId">Stable resident identifier.</param>
    /// <param name="part">Attribute or draw slot name.</param>
    /// <param name="candidateKey">Candidate key being scored.</param>
    /// <returns>A deterministic double strictly greater than 0 and strictly less than 1.</returns>
    public static double Unit(ulong seed, string personId, string part, string candidateKey)
    {
        ulong h = Hash(seed, personId, part, candidateKey);
        return ((h >> 11) + 0.5) * InvTwoPow53;
    }

    /// <summary>
    /// Monotone share gate: increasing <paramref name="probability"/> can only turn <see langword="false"/>
    /// into <see langword="true"/>, never flipping an existing <see langword="true"/> back to <see langword="false"/>.
    /// </summary>
    /// <param name="seed">Place or world seed.</param>
    /// <param name="personId">Stable resident identifier.</param>
    /// <param name="part">Gate name.</param>
    /// <param name="probability">Selection probability in <c>[0, 1]</c>.</param>
    /// <returns><see langword="true"/> when the resident passes the gate.</returns>
    public static bool Chance(ulong seed, string personId, string part, double probability)
    {
        if (probability <= 0.0) return false;
        if (probability >= 1.0) return true;
        return Unit(seed, personId, part, "gate") < probability;
    }

    /// <summary>Deterministic integer in <c>[minInclusive, maxInclusive]</c>.</summary>
    /// <param name="seed">Place or world seed.</param>
    /// <param name="personId">Stable resident identifier.</param>
    /// <param name="part">Attribute or draw slot name.</param>
    /// <param name="key">Sub-key distinguishing the range draw.</param>
    /// <param name="minInclusive">Minimum value (inclusive).</param>
    /// <param name="maxInclusive">Maximum value (inclusive).</param>
    /// <returns>A deterministic integer in <c>[minInclusive, maxInclusive]</c>.</returns>
    public static int RangeInt(ulong seed, string personId, string part, string key, int minInclusive, int maxInclusive)
    {
        if (maxInclusive <= minInclusive) return minInclusive;
        ulong span = (ulong)(maxInclusive - minInclusive) + 1UL;
        ulong h = Hash(seed, personId, part, key);
        return minInclusive + (int)(h % span);
    }

    /// <summary>
    /// Unweighted per-candidate keyed draw.
    /// Order-independent and strictly subset-monotone on additions.
    /// </summary>
    /// <param name="seed">Place or world seed.</param>
    /// <param name="personId">Stable resident identifier.</param>
    /// <param name="part">Attribute or draw slot name.</param>
    /// <param name="candidates">Non-empty list of candidate keys.</param>
    /// <returns>The winning candidate key.</returns>
    public static string Pick(ulong seed, string personId, string part, IReadOnlyList<string> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        if (candidates.Count == 0)
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"No candidates provided for '{part}'."), nameof(candidates));

        string bestKey = candidates[0];
        ulong bestHash = Hash(seed, personId, part, bestKey);
        for (int i = 1; i < candidates.Count; i++)
        {
            string key = candidates[i];
            ulong hash = Hash(seed, personId, part, key);
            if (hash > bestHash || (hash == bestHash && string.CompareOrdinal(key, bestKey) < 0))
            {
                bestHash = hash;
                bestKey = key;
            }
        }
        return bestKey;
    }

    /// <summary>
    /// Weighted per-candidate keyed draw using A-Res exponential race keys:
    /// <c>score(k) = -ln(Unit(seed, personId, part, k)) / weight(k)</c>, picking the minimum score.
    /// Guarantees exact weighted probabilities <c>w_k / sum(w)</c>, complete order independence,
    /// and strict addition stability: adding a new candidate only changes draws that now pick that new candidate.
    /// </summary>
    /// <param name="seed">Place or world seed.</param>
    /// <param name="personId">Stable resident identifier.</param>
    /// <param name="part">Attribute or draw slot name.</param>
    /// <param name="candidates">Non-empty list of weighted candidates.</param>
    /// <returns>The winning candidate key.</returns>
    public static string PickWeighted(ulong seed, string personId, string part, IReadOnlyList<(string Key, double Weight)> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        if (candidates.Count == 0)
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"No weighted candidates provided for '{part}'."), nameof(candidates));

        string? bestKey = null;
        double bestScore = double.PositiveInfinity;
        for (int i = 0; i < candidates.Count; i++)
        {
            (string key, double weight) = candidates[i];
            if (weight <= 0.0 || !double.IsFinite(weight)) continue;
            double score = -Math.Log(Unit(seed, personId, part, key)) / weight;
            if (bestKey is null
                || score < bestScore
                || (score == bestScore && string.CompareOrdinal(key, bestKey) < 0))
            {
                bestScore = score;
                bestKey = key;
            }
        }

        if (bestKey is not null)
            return bestKey;

        string[] keys = new string[candidates.Count];
        for (int i = 0; i < candidates.Count; i++)
            keys[i] = candidates[i].Key;
        return Pick(seed, personId, part, keys);
    }

    /// <summary>
    /// Returns all candidates ranked best-first by <see cref="Hash"/> (ordinal tie-break),
    /// used for deterministic fallback when resolving unique names within a place.
    /// </summary>
    /// <param name="seed">Place or world seed.</param>
    /// <param name="personId">Stable resident identifier.</param>
    /// <param name="part">Attribute or draw slot name.</param>
    /// <param name="candidates">Candidates to rank.</param>
    /// <returns>A newly allocated array containing all candidates ordered from highest to lowest hash.</returns>
    public static string[] RankAll(ulong seed, string personId, string part, IReadOnlyList<string> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        string[] copy = [.. candidates];
        Array.Sort(copy, (a, b) =>
        {
            ulong ha = Hash(seed, personId, part, a);
            ulong hb = Hash(seed, personId, part, b);
            int cmp = hb.CompareTo(ha);
            return cmp != 0 ? cmp : string.CompareOrdinal(a, b);
        });
        return copy;
    }

    private static ulong MixString(ulong h, string value)
    {
        h = (h ^ (ulong)value.Length) * FnvPrime;
        for (int i = 0; i < value.Length; i++)
            h = (h ^ value[i]) * FnvPrime;
        return (h ^ 0xFFUL) * FnvPrime;
    }

    private static ulong Finalize(ulong h)
    {
        h = (h ^ (h >> 30)) * 0xbf58476d1ce4e5b9UL;
        h = (h ^ (h >> 27)) * 0x94d049bb133111ebUL;
        return h ^ (h >> 31);
    }
}
