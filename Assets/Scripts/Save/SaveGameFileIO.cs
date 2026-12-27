using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Strategy.Maps;
using Strategy.Units;
using UnityEngine;

namespace Strategy.Save
{
    public static class SaveGameFileIO
    {
        private const string SaveFolderName = "Saves";
        private const string QuickSaveFileName = "quick_save.json";
        private const string ManualPrefix = "manual_";
        private const string AutoPrefix = "autosave_";
        private const int AutoSlotCount = 3;

        public static string SaveDirectory => Path.Combine(Application.persistentDataPath, SaveFolderName);
        public static string QuickSavePath => Path.Combine(SaveDirectory, QuickSaveFileName);
        public static string NewManualSavePath() => Path.Combine(SaveDirectory,
            ManualPrefix + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff") + "_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".json");

        public static string NextAutoSavePath()
        {
            string oldest = null;
            DateTime oldestTime = DateTime.MaxValue;
            for (int i = 1; i <= AutoSlotCount; i++)
            {
                string path = Path.Combine(SaveDirectory, AutoPrefix + i + ".json");
                if (!File.Exists(path) && !File.Exists(path + ".bak")) return path;
                DateTime time = File.GetLastWriteTimeUtc(File.Exists(path) ? path : path + ".bak");
                if (time >= oldestTime) continue;
                oldest = path;
                oldestTime = time;
            }
            return oldest;
        }

        public static void WriteQuickSave(SaveGameSnapshot snapshot)
        {
            if (!TryWrite(QuickSavePath, snapshot, out string error))
                throw new IOException(error);
        }

        // Повністю записуємо і синхронізуємо тимчасовий файл у тій самій папці.
        // Лише тоді замінюємо попередній сейв; не перезаписуємо робочу резервну копію пошкодженим файлом.
        public static bool TryWrite(string path, SaveGameSnapshot snapshot, out string error)
        {
            error = null;
            string temporary = null;
            try
            {
                if (!IsSnapshotValid(snapshot) || string.IsNullOrWhiteSpace(path))
                    throw new ArgumentException("Invalid save snapshot.");
                path = Path.GetFullPath(path);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";

                byte[] content = Encoding.UTF8.GetBytes(JsonUtility.ToJson(snapshot, true));
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(content, 0, content.Length);
                    stream.Flush(true);
                }

                if (File.Exists(path))
                {
                    string backup = TryReadFile(path, out _, out _) ? path + ".bak" : null;
                    File.Replace(temporary, path, backup);
                }
                else
                    File.Move(temporary, path);
                return true;
            }
            catch (Exception exception)
            {
                error = exception.Message;
                return false;
            }
            finally
            {
                if (temporary != null)
                {
                    try { if (File.Exists(temporary)) File.Delete(temporary); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
        }

        public static bool TryRead(string path, out SaveGameSnapshot snapshot) =>
            TryRead(path, out snapshot, out _);

        public static bool TryRead(string path, out SaveGameSnapshot snapshot, out bool usedBackup)
        {
            snapshot = null;
            usedBackup = false;
            if (string.IsNullOrWhiteSpace(path)) return false;
            if (TryReadFile(path, out snapshot, out _)) return true;
            if (TryReadFile(path + ".bak", out snapshot, out _))
            {
                usedBackup = true;
                return true;
            }
            return false;
        }

        private static bool TryReadFile(string path, out SaveGameSnapshot snapshot, out string error)
        {
            snapshot = null;
            error = null;
            if (!File.Exists(path)) return false;
            try
            {
                var parsed = JsonUtility.FromJson<SaveGameSnapshot>(File.ReadAllText(path));
                if (!IsSnapshotValid(parsed))
                    throw new InvalidDataException("Invalid or unsupported save snapshot.");
                snapshot = parsed;
                return true;
            }
            catch (Exception exception)
            {
                error = exception.Message;
                return false;
            }
        }

        private static bool IsSnapshotValid(SaveGameSnapshot snapshot)
        {
            if (snapshot == null || string.IsNullOrWhiteSpace(snapshot.mapId) ||
                snapshot.teams == null || snapshot.teams.Count < 2 || snapshot.teams.Count > 8 ||
                snapshot.resources == null || snapshot.buildings == null || snapshot.units == null ||
                snapshot.outposts == null)
                return false;

            if (!string.IsNullOrWhiteSpace(snapshot.version) &&
                (!int.TryParse(snapshot.version, out int version) ||
                 !int.TryParse(SaveGameSnapshot.CurrentVersion, out int current) || version < 1 || version > current))
                return false;

            // Вибулі команди залишаються у списку учасників; відсутність їхніх будівель є коректною.
            var teams = new HashSet<TeamType>();
            foreach (var slot in snapshot.teams)
            {
                if (slot.team == TeamType.Neutral || !Enum.IsDefined(typeof(TeamType), slot.team) || !teams.Add(slot.team))
                    return false;
            }
            if (!teams.Contains(snapshot.localTeam)) return false;

            foreach (var building in snapshot.buildings)
                if (building == null || string.IsNullOrWhiteSpace(building.buildingId)) return false;
            foreach (var unit in snapshot.units)
                if (string.IsNullOrWhiteSpace(unit.unitId)) return false;
            return true;
        }

        public static void GetSaveFiles(List<string> results)
        {
            if (results == null) return;

            results.Clear();
            if (!Directory.Exists(SaveDirectory)) return;
            results.AddRange(Directory.GetFiles(SaveDirectory, "*.json"));
            foreach (string backup in Directory.GetFiles(SaveDirectory, "*.json.bak"))
            {
                string primary = backup.Substring(0, backup.Length - 4);
                if (!File.Exists(primary)) results.Add(primary);
            }
            results.Sort((first, second) => LastSaveWrite(second).CompareTo(LastSaveWrite(first)));
        }

        public static string GetDisplayName(string path, MapCatalog catalog)
        {
            return GetDisplayName(path, catalog, 0);
        }

        public static string GetDisplayName(string path, MapCatalog catalog, int displayIndex)
        {
            string prefix = FormatSavePrefix(path, displayIndex);
            if (!TryRead(path, out SaveGameSnapshot snapshot, out bool usedBackup))
                return prefix + " • Пошкоджено";

            string mapName = snapshot.mapId;
            MapDefinition map = catalog != null ? catalog.FindById(snapshot.mapId) : null;
            if (map != null) mapName = map.DisplayName;
            string timestamp = ResolveDisplayTimestamp(path, snapshot.savedAtUtc);
            return $"{prefix} • {timestamp} • {mapName}" + (usedBackup ? " (резерв)" : "");
        }

        private static string FormatSavePrefix(string path, int displayIndex)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            if (name == "quick_save") return "Швидке збереження";
            if (name.StartsWith(AutoPrefix, StringComparison.Ordinal)) return "Автозбереження " + name.Substring(AutoPrefix.Length);
            if (name.StartsWith(ManualPrefix, StringComparison.Ordinal)) return $"Збереження {Mathf.Max(1, displayIndex + 1)}";
            return $"Сейв {Mathf.Max(1, displayIndex + 1)}";
        }

        private static DateTime LastSaveWrite(string path) => File.GetLastWriteTimeUtc(File.Exists(path) ? path : path + ".bak");

        private static string ResolveDisplayTimestamp(string path, string savedAtUtc)
        {
            if (!string.IsNullOrWhiteSpace(savedAtUtc) && DateTime.TryParse(savedAtUtc, out DateTime parsed))
                return parsed.ToLocalTime().ToString("dd.MM.yyyy HH:mm");
            return LastSaveWrite(path).ToLocalTime().ToString("dd.MM.yyyy HH:mm");
        }
    }
}
