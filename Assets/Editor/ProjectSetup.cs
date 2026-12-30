using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PlanetX.Editor
{
    /// <summary>
    /// Finishes the project the first time it is opened: creates the start scene, adds it to the build and sets the
    /// application icon. It only fills in what is missing, so later changes made in the editor are kept.
    /// </summary>
    public static class ProjectSetup
    {
        public const string ScenePath = "Assets/Scenes/Main.unity";
        private const string IconPath = "Assets/Art/Icon/AppIcon.png";

        [InitializeOnLoadMethod]
        private static void OnLoad()
        {
            // Assets are not ready while scripts are still loading.
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode || Application.isBatchMode) return;
                Ensure();
            };
        }

        [MenuItem("Planet X/Open Action Logs")]
        public static void OpenActionLogs()
        {
            System.IO.Directory.CreateDirectory(Game.ActionLogFiles.Folder);
            EditorUtility.OpenWithDefaultApp(Game.ActionLogFiles.Folder);
        }

        [MenuItem("Planet X/Repair Project Setup")]
        public static void Ensure()
        {
            EnsureScene();
            EnsureIcon();
        }

        private static void EnsureScene()
        {
            Scene open = SceneManager.GetActiveScene();
            bool untitled = string.IsNullOrEmpty(open.path) && !open.isDirty;
            if (!File.Exists(ScenePath))
            {
                if (!untitled) return; // never replace a scene somebody is working on
                Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
                Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                EditorSceneManager.SaveScene(scene, ScenePath);
            }
            else if (untitled)
            {
                EditorSceneManager.OpenScene(ScenePath);
            }

            if (EditorBuildSettings.scenes.All(s => s.path != ScenePath))
                EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) }.Concat(EditorBuildSettings.scenes).ToArray();
        }

        private static void EnsureIcon()
        {
            Texture2D[] current = PlayerSettings.GetIcons(NamedBuildTarget.Unknown, IconKind.Any);
            if (current != null && current.Any(t => t != null)) return;
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath);
            if (icon == null)
            {
                Debug.LogWarning("Application icon not found at " + IconPath);
                return;
            }
            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
            AssetDatabase.SaveAssets();
        }
    }
}
