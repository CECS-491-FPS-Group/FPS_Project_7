using UnityEngine;

// Host-authoritative checkpoint, carried in the existing migration messages.
// No player can submit a checkpoint to the server through a client RPC.
public static class MatchMigrationState
{
    public struct Player
    {
        public string Token;
        public Vector3 Position;
        public Quaternion Rotation;
        public bool HasHealth;
        public Health.RejoinState Health;
        public bool HasWeapon;
        public HitscanShooter.RejoinState Weapon;
    }

    public struct Score
    {
        public string Token;
        public MatchScoreboard.Row Row;
    }

    public struct Balance
    {
        public string Token;
        public int Amount;
    }

    public struct BoostEffect
    {
        public string Token;
        public MatchBoosts.Kind Kind;
        public double Remaining;
    }

    public struct Checkpoint
    {
        public bool Valid;
        public double CapturedAt;
        public RoundTimer.gameStates Phase;
        public bool Running;
        public double Remaining;
        public double IncomeRemaining;
        public Player[] Players;
        public Score[] Scores;
        public Balance[] Balances;
        // Pickup.Expires is stored as remaining seconds, not a server tick deadline.
        public MatchBoosts.Pickup[] Pickups;
        public BoostEffect[] Effects;
        public int NextPickupId;
        public double NextPickupRemaining;
    }
}
