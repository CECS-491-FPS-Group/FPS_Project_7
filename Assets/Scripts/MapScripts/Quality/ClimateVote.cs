using System.Collections.Generic;

/// <summary>Resolves the lobby's climate vote. Each player votes for a climate id or for Random; the most-voted climate wins,
/// ties are broken at random, and a Random win (or no votes) picks a weighted random climate. Pure logic, ready to call from the lobby code.</summary>
public static class ClimateVote
{
    public const string RandomChoice = "random";

    public static ClimateProfile Resolve(IEnumerable<string> votes, ClimateCatalog catalog, System.Random random)
    {
        Dictionary<string, int> tally = new Dictionary<string, int>();
        if (votes != null)
        {
            foreach (string vote in votes)
            {
                if (string.IsNullOrEmpty(vote))
                {
                    continue;
                }

                string key = vote.ToLowerInvariant();
                if (key != RandomChoice && (catalog == null || catalog.Find(key) == null))
                {
                    continue;
                }

                int count;
                tally.TryGetValue(key, out count);
                tally[key] = count + 1;
            }
        }

        int best = 0;
        List<string> leaders = new List<string>();
        foreach (KeyValuePair<string, int> entry in tally)
        {
            if (entry.Value > best)
            {
                best = entry.Value;
                leaders.Clear();
                leaders.Add(entry.Key);
            }
            else if (entry.Value == best)
            {
                leaders.Add(entry.Key);
            }
        }

        string winner = leaders.Count > 0 ? leaders[random.Next(leaders.Count)] : RandomChoice;
        if (winner != RandomChoice && catalog != null)
        {
            return catalog.Find(winner);
        }

        if (catalog == null)
        {
            return null;
        }

        DeterministicRandom rng = new DeterministicRandom((uint)random.Next());
        return catalog.PickRandom(ref rng);
    }
}
