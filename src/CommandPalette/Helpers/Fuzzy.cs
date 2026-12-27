using System;
using System.Collections.Generic;
using System.Linq;
using Ludex.Core;

namespace Ludex;

/// <summary>
/// Subsequence matcher for the game searches. The toolkit's own fuzzy matcher is internal, and
/// the manifest has ~14k names to scan per keystroke, so this is a plain single pass.
/// </summary>
internal static class Fuzzy
{
    /// <summary>Games whose database or store name matches, best first; all of them for a blank query.</summary>
    public static IEnumerable<GameWithPaths> Filter(string query, IEnumerable<GameWithPaths> games)
    {
        if (string.IsNullOrWhiteSpace(query)) return games;

        return games
            .Select(game => (Game: game, Score: Math.Max(Score(query, game.Name), Score(query, game.DetectedName))))
            .Where(match => match.Score > 0)
            .OrderByDescending(match => match.Score)
            .Select(match => match.Game);
    }

    /// <returns>0 when the query does not match; higher is better.</returns>
    public static int Score(string query, string target)
    {
        var score = 0;
        var streak = 0;
        var matched = 0;
        var needed = 0;

        foreach (var c in query)
            if (!char.IsWhiteSpace(c)) needed++;

        if (needed == 0) return 0;

        var qi = 0;
        for (var ti = 0; ti < target.Length && matched < needed; ti++)
        {
            while (qi < query.Length && char.IsWhiteSpace(query[qi])) qi++;

            if (char.ToUpperInvariant(target[ti]) != char.ToUpperInvariant(query[qi]))
            {
                streak = 0;
                continue;
            }

            score += 1 + (streak * 2);
            if (ti == 0 || !char.IsLetterOrDigit(target[ti - 1])) score += 5;

            streak++;
            qi++;
            matched++;
        }

        if (matched < needed) return 0;

        if (target.StartsWith(query, StringComparison.OrdinalIgnoreCase)) score += 20;
        else if (target.Contains(query, StringComparison.OrdinalIgnoreCase)) score += 10;

        return Math.Max(1, score - ((target.Length - needed) / 4));
    }
}
