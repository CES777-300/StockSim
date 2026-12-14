using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace StockSim.EditorTools
{
    [InitializeOnLoad]
    public static class EnsureMarketScene
    {
        public const string ScenePath = "Assets/_Project/Scenes/Market.unity";
        public static readonly Color Background = new Color(0.055f, 0.067f, 0.086f, 1f);

        static EnsureMarketScene()
        {
            if (Application.isBatchMode)
                return;
            EditorApplication.delayCall += EnsureIfNeeded;
        }

        static void EnsureIfNeeded()
        {
            if (Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode)
                return;
            if (!File.Exists(ScenePath) || !File.ReadAllText(ScenePath).Contains("m_Name: Main Camera"))
                Repair();
        }

        public static void Repair()
        {
            if (!AssetDatabase.IsValidFolder("Assets/_Project/Scenes"))
            {
                if (!AssetDatabase.IsValidFolder("Assets/_Project"))
                    AssetDatabase.CreateFolder("Assets", "_Project");
                AssetDatabase.CreateFolder("Assets/_Project", "Scenes");
            }

            Scene scene = File.Exists(ScenePath)
                ? EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single)
                : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            EnsureCamera();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(ScenePath, true)
            };
        }

        static void EnsureCamera()
        {
            Camera camera = null;
            Camera[] cameras = Object.FindObjectsByType<Camera>(FindObjectsInactive.Include);
            for (int i = 0; i < cameras.Length; i++)
            {
                if (cameras[i].CompareTag("MainCamera"))
                {
                    camera = cameras[i];
                    break;
                }
            }

            if (camera == null)
            {
                var go = new GameObject("Main Camera");
                camera = go.AddComponent<Camera>();
                go.tag = "MainCamera";
                if (Object.FindAnyObjectByType<AudioListener>() == null)
                    go.AddComponent<AudioListener>();
            }

            camera.gameObject.name = "Main Camera";
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Background;
            camera.transform.position = new Vector3(0f, 0f, -10f);
            camera.nearClipPlane = 0.3f;
            camera.farClipPlane = 1000f;
        }
    }
}
