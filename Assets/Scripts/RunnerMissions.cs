using UnityEngine;

// Side missions: three at a time. Finishing all three earns a chest, a key and some coins, and brings the next,
// slightly harder set. Progress is kept between runs, except for the "in one run" goals, which start over each run.
public static class RunnerMissions
{
    public enum Goal { Coins, DistanceInRun, Jumps, PowerUps, CoinsInRun, Ducks, Distance, Smashes, ScoreInRun, Keys }

    readonly struct Template
    {
        public readonly Goal Goal; public readonly int Start, Step, Most; public readonly string Text;
        public Template(Goal goal, int start, int step, int most, string text) { Goal = goal; Start = start; Step = step; Most = most; Text = text; }
        public bool SingleRun => Goal == Goal.DistanceInRun || Goal == Goal.CoinsInRun || Goal == Goal.ScoreInRun;
    }

    // Three neighbours in this list are always three different kinds of goal.
    static readonly Template[] Templates =
    {
        new(Goal.Coins, 150, 100, 1000, "{0} ALTIN TOPLA"),
        new(Goal.DistanceInRun, 800, 400, 4000, "TEK KOŞUDA {0} M GİT"),
        new(Goal.Jumps, 10, 5, 40, "{0} KEZ ZIPLA"),
        new(Goal.PowerUps, 4, 2, 16, "{0} GÜÇ TOPLA"),
        new(Goal.CoinsInRun, 60, 30, 300, "TEK KOŞUDA {0} ALTIN TOPLA"),
        new(Goal.Ducks, 6, 3, 24, "{0} KEZ EĞİL"),
        new(Goal.Distance, 3000, 1500, 15000, "TOPLAM {0} M GİT"),
        new(Goal.Smashes, 3, 2, 15, "BOOST İLE {0} ENGEL PARÇALA"),
        new(Goal.ScoreInRun, 1500, 1000, 10000, "TEK KOŞUDA {0} PUAN YAP"),
        new(Goal.Keys, 1, 1, 3, "{0} ANAHTAR BUL"),
    };

    public const int PerSet = 3;
    const int BaseCoins = 100, CoinsPerSet = 50, MostCoins = 600;

    static readonly int[] progress = new int[PerSet];
    static bool loaded;
    static string completed;

    public static int Set => RunnerSave.GetInt("mission_set", 0);
    public static int RewardCoins => Mathf.Min(MostCoins, BaseCoins + CoinsPerSet * Set);

    static Template TemplateOf(int slot) => Templates[(Set * PerSet + slot) % Templates.Length];

    public static int Target(int slot)
    {
        var t = TemplateOf(slot);
        int round = (Set * PerSet + slot) / Templates.Length;     // times this goal has come round before
        return Mathf.Min(t.Most, t.Start + t.Step * round);
    }

    public static string Text(int slot) => string.Format(TemplateOf(slot).Text, Target(slot).ToString("N0"));
    public static int Progress(int slot) { Load(); return Mathf.Min(progress[slot], Target(slot)); }
    public static bool Done(int slot) => Progress(slot) >= Target(slot);

    public static bool AllDone
    {
        get
        {
            for (int i = 0; i < PerSet; i++) if (!Done(i)) return false;
            return true;
        }
    }

    static void Load()
    {
        if (loaded) return;
        loaded = true;
        for (int i = 0; i < PerSet; i++) progress[i] = RunnerSave.GetInt("mission_progress" + i, 0);
    }

    public static void Flush()
    {
        if (!loaded) return;
        for (int i = 0; i < PerSet; i++) RunnerSave.SetInt("mission_progress" + i, progress[i]);
        RunnerSave.Save();
    }

    // A new run: goals that must be met in one run start from nothing, unless already met.
    public static void BeginRun()
    {
        Load();
        for (int i = 0; i < PerSet; i++) if (TemplateOf(i).SingleRun && !Done(i)) progress[i] = 0;
    }

    // Counts towards the goals that add up over time.
    public static void Add(Goal goal, int amount) => Change(goal, amount, false);

    // Reports how far this run has got, for the "in one run" goals.
    public static void Best(Goal goal, int value) => Change(goal, value, true);

    static void Change(Goal goal, int value, bool best)
    {
        Load();
        for (int i = 0; i < PerSet; i++)
        {
            var t = TemplateOf(i);
            if (t.Goal != goal || progress[i] >= Target(i)) continue;
            progress[i] = best ? Mathf.Max(progress[i], value) : progress[i] + value;
            if (progress[i] >= Target(i)) { completed = Text(i); Flush(); }
        }
    }

    // The mission that has just been completed, once; null otherwise.
    public static string TakeCompleted() { var c = completed; completed = null; return c; }

    // Hands over the reward for a finished set and moves on to the next one.
    public static bool Claim()
    {
        if (!AllDone) return false;
        RunnerSave.Bank += RewardCoins;
        RunnerSave.Chests++;
        RunnerSave.Keys++;
        RunnerSave.SetInt("mission_set", Set + 1);
        for (int i = 0; i < PerSet; i++) progress[i] = 0;
        Flush();
        return true;
    }
}

// Treasure chests: found on the water or earned from missions, opened with a key. One more is free every day.
public static class RunnerChests
{
    const int SmallMin = 150, SmallMax = 300, MediumMin = 400, MediumMax = 700, Jackpot = 1500, SkinFallback = 2000;
    const float SmallChance = .45f, MediumChance = .77f, KeysChance = .89f, JackpotChance = .96f;

    static int Today => (int)(System.DateTime.Now.Date - new System.DateTime(2024, 1, 1)).TotalDays;

    public static bool DailyReady => RunnerSave.GetInt("daily_chest_day", -1) != Today;
    public static bool CanOpen => RunnerSave.Chests > 0 && RunnerSave.Keys > 0;

    // Opens a chest and returns what was inside, already added to the save. Null when it cannot be opened.
    public static string Open(bool daily)
    {
        if (daily)
        {
            if (!DailyReady) return null;
            RunnerSave.SetInt("daily_chest_day", Today);
        }
        else
        {
            if (!CanOpen) return null;
            RunnerSave.Chests--; RunnerSave.Keys--;
        }
        string reward = Roll();
        RunnerSave.Save();
        return reward;
    }

    static string Roll()
    {
        float roll = Random.value;
        if (roll < SmallChance) return Coins(Random.Range(SmallMin, SmallMax + 1));
        if (roll < MediumChance) return Coins(Random.Range(MediumMin, MediumMax + 1));
        if (roll < KeysChance) { RunnerSave.Keys += 2; return "+2 ANAHTAR!"; }
        if (roll < JackpotChance) return Coins(Jackpot);
        // the rarest prize: a pirate the player does not own yet
        for (int i = 1; i < RunnerCatalog.Pirates.Length; i++)
        {
            if (RunnerSave.Owns("pirate", i)) continue;
            RunnerSave.Grant("pirate", i);
            return RunnerCatalog.Pirates[i].Name + "!";
        }
        return Coins(SkinFallback);
    }

    static string Coins(int amount)
    {
        RunnerSave.Bank += amount;
        return "+" + amount.ToString("N0") + " ALTIN!";
    }
}
