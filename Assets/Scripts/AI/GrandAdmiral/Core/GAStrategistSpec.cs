namespace Osiris.GrandAdmiral
{
    public enum GADecision { Fleet = 0, Build = 1, Ground = 2 }

    public static class GAStrategistSpec
    {
        public const int GalacticSchema = 1;
        public const int CampaignRecordSchema = 1;

        public const int LogPowerRatio = 0, LogPlayerRatio = 1, PowerShare = 2, PlanetShare = 3, ValueShare = 4,
            LogIncomeRatio = 5, RecentLosses = 6, Raided = 7, RaiderIsPlayer = 8, BorderPressure = 9, TotalThreat = 10,
            InteriorShare = 11, Fleets = 12, IdleFleets = 13, Transports = 14, Regiments = 15, Credits = 16,
            ShipyardShare = 17, StationShare = 18, LostValue = 19, Time = 20, VsPlayer = 21, Rivals = 22,
            PopHeadroom = 23, YardTier = 24, Income = 25, FrontierShare = 26, EnemyFleetsSeen = 27,
            GroundContested = 28, Sieges = 29;
        public const int NFeatures = 30;

        public const int FOrderContinue = 0, FOrderHold = 1, FOrderMove = 2, FOrderAttack = 3, FOrderDetach = 4, FOrderMerge = 5,
            FFleetPowerShare = 6, FLogOdds = 7, FLogTargetValue = 8, FHops = 9, FThreatAtTarget = 10, FFriendlyInbound = 11,
            FTargetOwnerPlayer = 12, FTargetOwnerRaider = 13, FTargetWasOurs = 14, FTargetChokepoint = 15,
            FTargetFrontline = 16, FTargetOwned = 17, FTransportsAboard = 18, FGroundDefenders = 19, FFleetHealth = 20,
            FThreatHere = 21, FTargetHasYard = 22, FTargetNeutral = 23;
        public const int FleetWidth = 24;

        public const int BKindSave = 0, BKindShip = 1, BKindShipyard = 2, BKindYardUpgrade = 3, BKindStation = 4,
            BKindTaxOffice = 5, BKindGroundBuilding = 6, BKindRegiment = 7, BKindProbe = 8, BRoleFirst = 9,
            BCostOverCredits = 15, BLogPowerPerCost = 16, BRoleShortfall = 17, BSiteThreat = 18, BSiteFrontline = 19,
            BIncomeGain = 20, BSiteValue = 21;
        public const int BuildWidth = 22;

        public const int GMissionFirst = 0, GLogOdds = 7, GRegionValue = 8, GCaptives = 9, GOrbitHeld = 10,
            GCommittedShare = 11, GLogPlanetValue = 12, GRegionIsCapital = 13;
        public const int GroundWidth = 14;

        public const int MaxFleetsPerTick = 8;
        public const int MaxFleetCandidates = 8;
        public const int MaxBuildCandidates = 13;
        public const int MaxGroundCandidates = 11;
        public const int MaxBuildPicks = 3;
        public const int MaxTicks = 20;

        public static readonly int[] Widths = { FleetWidth, BuildWidth, GroundWidth };
        public static readonly int[] MaxCandidates = { MaxFleetCandidates, MaxBuildCandidates, MaxGroundCandidates };

        public static int Width(GADecision decision) => Widths[(int)decision];
    }
}
