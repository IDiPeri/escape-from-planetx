namespace PlanetX.Core
{
    /// <summary>Every gameplay number in one place, so tuning never means hunting through the code.</summary>
    public static class Balance
    {
        // Time
        public const float TickSeconds = 0.05f; // 20 simulation steps per second

        // Movement (metres per second)
        public const float WalkSpeed = 3.8f;
        public const float RoverSpeed = 11f;
        /// <summary>A badly damaged rover limps along at this fraction of full speed.</summary>
        public const float RoverMinSpeedFactor = 0.45f;

        // Carrying
        public const int FootCapacity = 1;
        public const int RoverCapacity = 3;

        // Reach (metres, added to the target's own radius)
        public const float FootReach = 2.2f;
        public const float RoverReach = 4f;
        public const float ShipRadius = 4.5f;

        // Batteries and generators
        public const int BatteryCount = 6;
        public const int GeneratorSlots = 3;
        public const float FullCharge = 0.999f;
        public const int StartingGenerators = 1;

        // Steam vents. Capacity and steam are measured in "full batteries".
        public const float VentLifetimeMin = 1500f;
        public const float VentLifetimeMax = 2700f;
        /// <summary>New vents open when the remaining steam drops below (charge still needed) x this.</summary>
        public const float SteamSafetyFactor = 1.4f;
        public const float UpkeepInterval = 20f;

        // Mining and crafting
        public const float MineSeconds = 1.6f;
        public const int GeneratorIron = 4, GeneratorCopper = 3;
        public const int RoverRepairIron = 1, RoverRepairCopper = 1;
        public const float RoverRepairAmount = 20f;
        public const int ShipRepairIron = 2, ShipRepairCopper = 1;
        public const float ShipRepairAmount = 10f;

        // Damage (health and hull run 0-100)
        public const float RockDamage = 6f;
        public const float RockHitRadius = 1.4f;
        public const float FallBaseDamage = 14f;
        public const float FallDamagePerMetre = 5f;
        public const float FallMinDrop = 1.4f;
        public const float FallSeconds = 0.9f;

        // Ship
        public const float StartingHull = 60f;
        public const float LaunchSeconds = 8f;
        public const float HopSeconds = 9f;
        public const float HopDamageChance = 0.85f;
        public const float HopDamageMin = 10f, HopDamageMax = 35f;
        public const float HopMinDistance = 60f;
        /// <summary>A rover parked this close to the ship is clamped on and travels with it.</summary>
        public const float RoverClampDistance = 14f;

        // Players. Everyone who joins lands in a ship of their own.
        public const int MaxPlayers = 4;
        /// <summary>A joining player comes down at least this far from every other ship.</summary>
        public const float JoinMinDistance = 70f;

        // Exploration (metres)
        public const float FootSight = 24f;
        public const float RoverSight = 30f;
        public const float ShipSight = 34f;
    }
}
