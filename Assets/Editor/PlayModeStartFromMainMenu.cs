#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Editor Play Mode always boots from MainMenu, matching standalone build order
/// (EditorBuildSettings first scene). Does not affect builds or scene files.
/// </summary>
[InitializeOnLoad]
internal static class PlayModeStartFromMainMenu
{
    private const string MainMenuScenePath = "Assets/Scenes/MainMenu.unity";

    static PlayModeStartFromMainMenu()
    {
        SceneAsset mainMenu = AssetDatabase.LoadAssetAtPath<SceneAsset>(MainMenuScenePath);
        if (mainMenu == null)
        {
            Debug.LogWarning(
                "PlayModeStartFromMainMenu: MainMenu scene missing at " + MainMenuScenePath);
            return;
        }

        if (EditorSceneManager.playModeStartScene != mainMenu)
            EditorSceneManager.playModeStartScene = mainMenu;
    }
}
#endif
