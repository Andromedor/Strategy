using System;
using System.Collections.Generic;
using Strategy.AI;
using Strategy.Core;
using Strategy.Units;
using UnityEngine;

namespace Strategy.Save
{
    [Serializable]
    public sealed class SaveGameSnapshot
    {
        public const string CurrentVersion = "3";

        public string version = CurrentVersion;
        public string savedAtUtc;
        public string mapId;
        public MatchLaunchMode mode;
        public SkirmishTeamMode teamMode;
        public TeamType localTeam;
        public int localPlayerId;
        public CameraSnapshot camera;
        public List<TeamSlotSnapshot> teams = new();
        public List<ResourceSnapshot> resources = new();
        public float baseIncomeElapsed;
        public List<UnitSnapshot> units = new();
        public List<SquadSnapshot> squads = new();
        public List<VehicleSquadAttackSnapshot> vehicleSquadAttacks;
        public List<ResearchSnapshot> research = new();
        public List<GroundWeaponSnapshot> weapons = new();
        public List<BuildingSnapshot> buildings = new();
        public List<OutpostSnapshot> outposts = new();
        public List<Vector4> craters = new();
        public List<BattlefieldInteriorSnapshot> interiors = new();
        public List<Strategy.Maps.FogExplorationSnapshot> fog = new();

        public MatchLaunchConfig ToLaunchConfig(Strategy.Maps.MapDefinition map)
        {
            List<TeamLaunchSlot> launchSlots = new();
            for (int i = 0; i < teams.Count; i++)
            {
                TeamSlotSnapshot team = teams[i];
                launchSlots.Add(new TeamLaunchSlot(
                    team.team,
                    team.allianceId,
                    team.controller,
                    team.playerId,
                    team.spawnSlotIndex,
                    team.playerName,
                    team.aiDifficulty,
                    team.startingResources));
            }

            return new MatchLaunchConfig(mode, teamMode, map, localTeam, localPlayerId, launchSlots);
        }
    }

    [Serializable]
    public struct TeamSlotSnapshot
    {
        public TeamType team;
        public int allianceId;
        public TeamControllerKind controller;
        public int playerId;
        public int spawnSlotIndex;
        public string playerName;
        public AiDifficultyLevel aiDifficulty;
        public int startingResources;
    }

    [Serializable]
    public struct ResourceSnapshot
    {
        public TeamType team;
        public int amount;
    }

    [Serializable]
    public struct CameraSnapshot
    {
        public bool hasCamera;
        public SerializableVector3 position;
        public SerializableQuaternion rotation;
        public bool orthographic;
        public float orthographicSize;
        public float fieldOfView;
    }

    [Serializable]
    public struct ResearchSnapshot
    {
        public TeamType team;
        public int completed, pending;
        public float remaining;
    }

    [Serializable]
    public sealed class SquadSnapshot
    {
        public string id, type;
        public TeamType team;
        public SquadOrder order;
        public SquadStance stance;
        public SerializableVector3 goal, outpost;
        public int leader, carrier;
        public int targetUnit = -1, targetBuilding = -1;
        public string targetSquadId, targetInteriorId;
        public SerializableVector3 lastKnownTarget;
        public int[] paid;
        public bool[] populatedSlots;
        public float remaining;
    }

    [Serializable]
    public struct VehicleSquadAttackSnapshot
    {
        public int vehicleIndex, preferredSlot;
        public string targetSquadId;
    }

    [Serializable]
    public struct BattlefieldInteriorSnapshot
    {
        public int networkId;
        public SerializableVector3 networkPosition;
        public string id;
        public float health;
    }

    [Serializable]
    public struct MagazineSnapshot
    {
        // 0 означає старе збереження без боєприпасів; 1 — порожній магазин.
        public int roundsPlusOne;
        public float reloadRemaining;
    }

    [Serializable]
    public struct UnitSnapshot
    {
        public int networkId, aimTargetId;
        public Strategy.Buildings.CoverGrade networkCover;
        public InfantryPosture networkPosture;
        public string squadId;
        public int slot;
        public string unitId;
        public bool unarmed;
        public string weaponId;
        public string secondaryWeaponId;
        public MagazineSnapshot activeMagazine, secondaryMagazine;
        public float machineGunHeat, machineGunCoolingRemaining;
        public float recoveryRemaining;
        public float suppression, suppressionRecoveryDelay;
        public float immobilizationRemaining;
        public TeamType team;
        public SerializableVector3 position;
        public SerializableQuaternion rotation;
        public float currentHealth;
        public bool repairActive;
    }

    [Serializable]
    public struct GroundWeaponSnapshot
    {
        public int networkId;
        public string weaponId;
        public int ownerUnitIndexPlusOne;
        public MagazineSnapshot magazine;
        public float lootRemaining;
        public SerializableVector3 position;
        public SerializableQuaternion rotation;
    }

    [Serializable]
    public sealed class BuildingSnapshot
    {
        public int networkId;
        public string buildingId;
        public TeamType team;
        public SerializableVector3 position;
        public SerializableQuaternion rotation;
        public float currentHealth;
        public bool repairActive;
        public bool isUnderConstruction;
        public float defenseCooldownRemaining;
        // 0 — ціль відсутня (включно зі старими збереженнями).
        public int defenseTargetUnitPlusOne, defenseTargetBuildingPlusOne;
        public bool defenseHasManualPoint, defenseNetworkHasManualTarget;
        public SerializableVector3 defenseManualPoint;
        public float constructionElapsedSeconds;
        public float constructionDurationSeconds;
        public SerializableVector2Int originCell;
        public int rotationSteps;
        public FactorySnapshot factory;
    }

    [Serializable]
    public sealed class FactorySnapshot
    {
        public string currentItemId;
        public float remainingSeconds;
        public List<string> queuedItemIds = new();
    }

    [Serializable]
    public struct OutpostSnapshot
    {
        public int networkId;
        public string sceneName;
        public SerializableVector3 position;
        public bool hasOwner;
        public TeamType owner;
        public bool hasCapturingTeam;
        public TeamType capturingTeam;
        public float captureProgressSeconds;
        public bool isUpgraded;
        public float resourceTimer;
    }

    [Serializable]
    public struct SerializableVector3
    {
        public float x;
        public float y;
        public float z;

        public SerializableVector3(Vector3 value)
        {
            x = value.x;
            y = value.y;
            z = value.z;
        }

        public Vector3 ToVector3()
        {
            return new Vector3(x, y, z);
        }
    }

    [Serializable]
    public struct SerializableQuaternion
    {
        public float x;
        public float y;
        public float z;
        public float w;

        public SerializableQuaternion(Quaternion value)
        {
            x = value.x;
            y = value.y;
            z = value.z;
            w = value.w;
        }

        public Quaternion ToQuaternion()
        {
            return new Quaternion(x, y, z, w);
        }
    }

    [Serializable]
    public struct SerializableVector2Int
    {
        public int x;
        public int y;

        public SerializableVector2Int(Vector2Int value)
        {
            x = value.x;
            y = value.y;
        }

        public Vector2Int ToVector2Int()
        {
            return new Vector2Int(x, y);
        }
    }
}
