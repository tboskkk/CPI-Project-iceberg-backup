using ClubPenguin;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Puts the launch step on the boot scene's content-system object. Safe to repeat.
// Headless: Unity -batchmode -quit -executeMethod BootSceneSetup.AddLaunchStep
public static class BootSceneSetup
{
	private const string BootScene = "Assets/Game/Core/Scenes/Boot.unity";

	[MenuItem("Iceberg/Content/Add Launch Step To Boot Scene")]
	public static void AddLaunchStep()
	{
		EditorSceneManager.OpenScene(BootScene, OpenSceneMode.Single);
		InitContentSystemAction contentSystem = Object.FindFirstObjectByType<InitContentSystemAction>(FindObjectsInactive.Include);
		if (contentSystem == null)
		{
			throw new System.InvalidOperationException("The boot scene has no InitContentSystemAction.");
		}
		if (contentSystem.GetComponent<InitContentPacksAction>() == null)
		{
			contentSystem.gameObject.AddComponent<InitContentPacksAction>();
			EditorSceneManager.MarkSceneDirty(contentSystem.gameObject.scene);
			EditorSceneManager.SaveScene(contentSystem.gameObject.scene);
		}
	}
}
