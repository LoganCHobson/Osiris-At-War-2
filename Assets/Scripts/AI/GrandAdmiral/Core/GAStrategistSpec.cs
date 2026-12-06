namespace Osiris.GrandAdmiral
{
    public enum GADecision { Fleet = 0, Build = 1, Ground = 2 }

    public static class GAStrategistSpec
    {
        public const int GalacticSchema = 3;
        public const int CampaignRecordSchema = 3;

        public const int LogPowerRatio = 0, LogPlayerRatio = 1, PowerShare = 2, PlanetShare = 3, ValueShare = 4,
            LogIncomeRatio = 5, RecentLosses = 6, Raided = 7, RaiderIsPlayer = 8, BorderPressure = 9, TotalThreat = 10,
            InteriorShare = 11, Fleets = 12, IdleFleets = 13, Transports = 14, Regiments = 15, Credits = 16,
            ShipyardShare = 17, StationShare = 18, LostValue = 19, Time = 20, VsPlayer = 21, Rivals = 22,
            PopHeadroom = 23, YardTier = 24, Income = 25, FrontierShare = 26, EnemyFleetsSeen = 27,
            GroundContested = 28, Sieges = 29, ThreatMixFirst = 30, ThreatKnown = 36, Era = 37, HeroesAlive = 38;
        public const int NFeatures = 39;

        public const int FOrderContinue = 0, FOrderHold = 1, FOrderMove = 2, FOrderAttack = 3, FOrderDetach = 4, FOrderMerge = 5,
            FFleetPowerShare = 6, FLogOdds = 7, FLogTargetValue = 8, FHops = 9, FThreatAtTarget = 10, FFriendlyInbound = 11,
            FTargetOwnerPlayer = 12, FTargetOwnerRaider = 13, FTargetWasOurs = 14, FTargetChokepoint = 15,
            FTargetFrontline = 16, FTargetOwned = 17, FTransportsAboard = 18, FGroundDefenders = 19, FFleetHealth = 20,
            FThreatHere = 21, FTargetHasYard = 22, FTargetNeutral = 23, FOrderTransfer = 24, FHeroAboard = 25, FHeroRank = 26,
            FHeroBuff = 27, FOtherPower = 28, FOtherBusy = 29, FPresetFirst = 30, FDetachShare = 34, FDetachCounter = 35;
        public const int FleetWidth = 36;
        public const int DetachPresets = 4;

        public const int BKindSave = 0, BKindShip = 1, BKindShipyard = 2, BKindYardUpgrade = 3, BKindStation = 4,
            BKindStationDemolish = 5, BKindTaxOffice = 6, BKindGroundBuilding = 7, BKindRegiment = 8, BKindTransport = 9,
            BKindProbe = 10, BRoleFirst = 11, BBuildingFirst = 17, BRegimentFirst = 25, BRegimentCommander = 28,
            BCostOverCredits = 29, BLogPowerPerCost = 30, BRoleShortfall = 31, BSiteThreat = 32, BSiteFrontline = 33,
            BIncomeGain = 34, BSiteValue = 35, BSiteHasYard = 36, BSiteHasStation = 37, BSiteBuildings = 38,
            BSiteGarrison = 39, BSiteContested = 40, BUnlocksTraining = 41, BTransportsShort = 42, BArmiesReady = 43,
            BIntelAge = 44, BHops = 45, BKindMinefield = 46, BTier = 47, BBuildTime = 48, BCounterScore = 49, BSiteAttacks = 50,
            BSiteAttackPower = 51, BSiteMinefield = 52, BYardRank = 53;
        public const int BuildWidth = 54;
        public const int GroundBuildingKinds = 8;

        public const int GMissionFirst = 0, GMissionBombard = 7, GLogOdds = 8, GRegionValue = 9, GCaptives = 10, GOrbitHeld = 11,
            GCommittedShare = 12, GLogPlanetValue = 13, GRegionIsCapital = 14, GRegionBattery = 15, GBombardment = 16,
            GRegionGarrison = 17;
        public const int GroundWidth = 18;

        public const int MaxFleetsPerTick = 8;
        public const int MaxFleetCandidates = 14;
        public const int MaxBuildCandidates = 48;
        public const int MaxGroundCandidates = 12;
        public const int MaxBuildPicks = 6;
        public const int MaxGroundPicks = 4;
        public const int MaxTicks = 20;

        public static readonly int[] Widths = { FleetWidth, BuildWidth, GroundWidth };
        public static readonly int[] MaxCandidates = { MaxFleetCandidates, MaxBuildCandidates, MaxGroundCandidates };

        public static int Width(GADecision decision) => Widths[(int)decision];
    }
}
