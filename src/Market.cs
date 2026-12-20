using System.Globalization;

namespace Alite;

public enum CargoUnit
{
    Tonnes,
    Kilograms,
    Grams
}

public readonly record struct CommoditySpec(
    int Id,
    string Name,
    byte BasePrice,
    sbyte Gradient,
    CargoUnit Unit,
    byte BaseQuantity,
    byte Mask
)
{
    public string UnitSuffix => Unit switch
    {
        CargoUnit.Tonnes => "t",
        CargoUnit.Kilograms => "kg",
        CargoUnit.Grams => "g",
        _ => "t"
    };
}

public readonly record struct MarketEntry(
    CommoditySpec Spec,
    int PriceTenths,
    int Available
);

public enum LaserMount
{
    Front = 0,
    Rear = 1,
    Left = 2,
    Right = 3
}

public enum EquipmentId
{
    Fuel = 0,
    Missile = 1,
    LargeCargoBay = 2,
    EcmSystem = 3,
    PulseLaser = 4,
    BeamLaser = 5,
    FuelScoops = 6,
    EscapePod = 7,
    EnergyBomb = 8,
    EnergyUnit = 9,
    DockingComputer = 10,
    GalacticHyperdrive = 11,
    MilitaryLaser = 12,
    MiningLaser = 13,
    /// <summary>Energy Shield Enhancer: the player takes 30% less damage.</summary>
    ShieldEnhancer = 14,
    /// <summary>Human Teleport Unit: beam down to a planet's surface site and explore it on foot.</summary>
    HumanTeleport = 15
}

public readonly record struct EquipmentSpec(
    EquipmentId Id,
    string Name,
    int PriceTenths,
    int MinTechLevel,
    bool IsLaser = false,
    byte LaserPower = 0
);

/// <summary>
/// Authentic C64 Elite market commodities (QQ23) and equipment catalog (PRXS).
/// </summary>
public static class MarketDatabase
{
    public static readonly CommoditySpec[] Commodities =
    [
        new(0,  "Food",         19,  -2, CargoUnit.Tonnes,    6,   0b00000001),
        new(1,  "Textiles",     20,  -1, CargoUnit.Tonnes,    10,  0b00000011),
        new(2,  "Radioactives", 65,  -3, CargoUnit.Tonnes,    2,   0b00000111),
        new(3,  "Slaves",       40,  -5, CargoUnit.Tonnes,    226, 0b00011111),
        new(4,  "Liquor/Wines", 83,  -5, CargoUnit.Tonnes,    251, 0b00001111),
        new(5,  "Luxuries",     196,  8, CargoUnit.Tonnes,    54,  0b00000011),
        new(6,  "Narcotics",    235, 29, CargoUnit.Tonnes,    8,   0b01111000),
        new(7,  "Computers",    154, 14, CargoUnit.Tonnes,    56,  0b00000011),
        new(8,  "Machinery",    117,  6, CargoUnit.Tonnes,    40,  0b00000111),
        new(9,  "Alloys",       78,   1, CargoUnit.Tonnes,    17,  0b00011111),
        new(10, "Firearms",     124, 13, CargoUnit.Tonnes,    29,  0b00000111),
        new(11, "Furs",         176, -9, CargoUnit.Tonnes,    220, 0b00111111),
        new(12, "Minerals",     32,  -1, CargoUnit.Tonnes,    53,  0b00000011),
        new(13, "Gold",         97,  -1, CargoUnit.Kilograms, 66,  0b00000111),
        new(14, "Platinum",     171, -2, CargoUnit.Kilograms, 55,  0b00011111),
        new(15, "Gem-Stones",   45,  -1, CargoUnit.Grams,     250, 0b00001111),
        new(16, "Alien Items",  53,  15, CargoUnit.Tonnes,    192, 0b00000111)
    ];

    // Prices match PRXS in elite-source.asm (10 * actual credits)
    public static readonly EquipmentSpec[] Equipment =
    [
        new(EquipmentId.Fuel,               "Fuel (per 0.1 LY)",  2,     1),
        new(EquipmentId.Missile,            "Missile",            300,   1),
        new(EquipmentId.LargeCargoBay,      "Large Cargo Bay",    4000,  1),
        new(EquipmentId.EcmSystem,          "E.C.M. System",      6000,  2),
        new(EquipmentId.PulseLaser,         "Pulse Laser",        4000,  3,  IsLaser: true, LaserPower: 15),
        new(EquipmentId.BeamLaser,          "Beam Laser",         10000, 4,  IsLaser: true, LaserPower: 25),
        new(EquipmentId.FuelScoops,         "Fuel Scoops",        5250,  5),
        new(EquipmentId.EscapePod,          "Escape Pod",         10000, 6),
        new(EquipmentId.EnergyBomb,         "Energy Bomb",        9000,  7),
        new(EquipmentId.EnergyUnit,         "Energy Unit",        15000, 8),
        new(EquipmentId.DockingComputer,    "Docking Computer",   10000, 9),
        new(EquipmentId.GalacticHyperdrive, "Galactic Hyperdrive",50000, 10),
        new(EquipmentId.MilitaryLaser,      "Military Laser",     60000, 10, IsLaser: true, LaserPower: 40),
        new(EquipmentId.MiningLaser,        "Mining Laser",       8000,  10, IsLaser: true, LaserPower: 20),
        new(EquipmentId.ShieldEnhancer,     "Shield Enhancer",    40000, 6),
        new(EquipmentId.HumanTeleport,      "Human Teleport Unit",30000, 7)
    ];

    public static MarketEntry[] GenerateMarket(StarSystem system, byte fluctuation)
    {
        var entries = new MarketEntry[Commodities.Length];
        for (int i = 0; i < Commodities.Length; i++)
        {
            var c = Commodities[i];
            int product = system.Economy * c.Gradient;
            int changing = fluctuation & c.Mask;
            int q = (c.BaseQuantity + changing - product) & 0xFF;
            if ((q & 0x80) != 0) q = 0;
            int avail = q & 0x3F;

            int price = ((c.BasePrice + changing + product) & 0xFF) * 4;
            entries[i] = new MarketEntry(c, price, avail);
        }
        return entries;
    }

    public static string FormatCredits(long tenths)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{tenths / 10.0:F1} Cr");
    }
}
