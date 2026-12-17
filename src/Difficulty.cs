namespace Alite;

/// <summary>Game difficulty, chosen per commander (at the start, or later while docked).</summary>
public enum Difficulty
{
    Easy = 0,     // the original balance (old saves load as Easy)
    Normal = 1,
    Hard = 2
}

/// <summary>
/// What each difficulty changes. Easy is the game as it was; Normal and Hard make fights tougher and pay more.
/// </summary>
public static class DifficultyRules
{
    /// <summary>Multiplier on all damage the player's ship takes.</summary>
    public static float IncomingDamage(Difficulty d) => d switch { Difficulty.Normal => 2.25f, Difficulty.Hard => 3.5f, _ => 1f };

    /// <summary>Multiplier on the player's shield and energy-bank recharge rates.</summary>
    public static float PlayerRecharge(Difficulty d) => d switch { Difficulty.Normal => 0.52f, Difficulty.Hard => 0.3f, _ => 1f };

    /// <summary>Flat damage added to every enemy laser hit before multipliers (lifts weak lasers most).</summary>
    public static float EnemyLaserBonus(Difficulty d) => d switch { Difficulty.Normal => 3.5f, Difficulty.Hard => 6f, _ => 0f };

    /// <summary>Seconds after a hit before shields and energy start recharging again (Easy: immediately).</summary>
    public static float RechargeDelay(Difficulty d) => d switch { Difficulty.Normal => 2.75f, Difficulty.Hard => 4.5f, _ => 0f };

    /// <summary>Added to the enemy laser hit chance (Easy: ~70% point-blank, ~25% at max range).</summary>
    public static float EnemyAccuracyBonus(Difficulty d) => d switch { Difficulty.Normal => 0.12f, Difficulty.Hard => 0.25f, _ => 0f };

    /// <summary>Multiplier on enemy ships' hull energy (they take longer to kill).</summary>
    public static float EnemyHull(Difficulty d) => d switch { Difficulty.Normal => 1.25f, Difficulty.Hard => 1.55f, _ => 1f };

    /// <summary>Multiplier on the pause between enemy laser shots (smaller = they fire more often).</summary>
    public static float EnemyFireInterval(Difficulty d) => d switch { Difficulty.Normal => 0.65f, Difficulty.Hard => 0.5f, _ => 1f };

    /// <summary>Multiplier on the per-check chance that an enemy launches a missile.</summary>
    public static float EnemyMissileChance(Difficulty d) => d switch { Difficulty.Normal => 1.4f, Difficulty.Hard => 2f, _ => 1f };

    /// <summary>Multiplier on the time between random encounters (smaller = busier, more dangerous space).</summary>
    public static float EncounterInterval(Difficulty d) => d switch { Difficulty.Normal => 0.85f, Difficulty.Hard => 0.7f, _ => 1f };

    /// <summary>Multiplier on mission rewards, bounties and bonuses.</summary>
    public static float RewardMult(Difficulty d) => d switch { Difficulty.Normal => 1.25f, Difficulty.Hard => 1.6f, _ => 1f };

    public static string Label(Difficulty d) => d switch { Difficulty.Normal => "NORMAL", Difficulty.Hard => "HARD", _ => "EASY" };

    public static string Summary(Difficulty d) => d switch
    {
        Difficulty.Normal => "2.25x damage, slower recharge (pauses 2.75s after hits), sharper enemy fire, +25% enemy hull. Rewards +25%.",
        Difficulty.Hard => "3.5x damage, very slow recharge (4.5s pause), deadly enemy aim, +55% hull, more raids. Rewards +60%.",
        _ => "Relaxed: the original balance. Standard damage, standard enemies, standard rewards."
    };

    /// <summary>Scales a credit amount (tenths) by the reward multiplier, rounded to whole credits.</summary>
    public static long ScaleReward(long tenths, Difficulty d)
    {
        if (tenths <= 0 || d == Difficulty.Easy) return tenths;
        return Math.Max(10, (long)Math.Round(tenths * RewardMult(d) / 10.0) * 10);
    }
}
