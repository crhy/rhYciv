namespace RhyCiv.Engine.Enums
{
    public enum BlockedReason
    {
        NotBlocked = 0,
        Zoc = 1,
        ZeroAttackStrength = 2,
        CannotAttackAirUnits = 3,
        EdgeOfMap = 4,
        NotAmphibious = 5,
        NoUnitSelected = 6,
        UnitTurnEnded = 7,
        UnitDead = 8,
        NotOnMap = 9,
        CannotAttackSea = 10,
        SubmarineCannotAttackLand = 11,
    }
}