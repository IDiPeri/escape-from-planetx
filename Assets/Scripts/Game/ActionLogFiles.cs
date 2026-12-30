using System;
using System.IO;
using System.Linq;
using PlanetX.Core;
using UnityEngine;

namespace PlanetX.Game
{
    /// <summary>Keeps one action log per game on this PC. Nothing is ever sent anywhere.</summary>
    public static class ActionLogFiles
    {
        private const int MaxFiles = 100;
        private const string Pattern = "actions-*.csv";

        public static string Folder => Path.Combine(Application.persistentDataPath, "ActionLogs");

        /// <summary>Returns null if the log cannot be written. The game works the same without it.</summary>
        public static ActionLog Start(IGameSession session, Func<Vec2> cameraFocus, string mode)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                // The names contain the date, so sorting by name puts the oldest first.
                string[] old = Directory.GetFiles(Folder, Pattern).OrderBy(f => f, StringComparer.Ordinal).ToArray();
                foreach (string file in old.Take(old.Length - MaxFiles + 1)) File.Delete(file);

                // The random part keeps two copies of the game on one PC apart.
                string name = $"actions-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N").Substring(0, 4)}.csv";
                var output = new StreamWriter(new FileStream(Path.Combine(Folder, name), FileMode.CreateNew, FileAccess.Write, FileShare.Read));
                return new ActionLog(output, session.Sim, session.LocalPlayerId, cameraFocus,
                    $"{mode}, planet {session.Sim.Map.Seed}, game version {Application.version}, screen {Screen.width}x{Screen.height}");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning("No action log for this game: " + e.Message);
                return null;
            }
        }
    }
}
