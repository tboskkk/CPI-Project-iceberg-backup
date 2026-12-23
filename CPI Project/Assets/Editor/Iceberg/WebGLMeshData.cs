using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Unity's "Optimize Mesh Data" leaves out what no material of a model needs, such as tangents, second texture coordinates or
// vertex colors. That makes the first download of a web build about 17 MB smaller. The setting is for all platforms at once,
// so it is only on while something is built for the web, packs and player alike: other builds and the project file stay as they are.
//
// Unity decides from the renderers in the build. Clothes have none: the game puts their models on a penguin while playing,
// and Unity then keeps everything. But a clothing model that is also on show as a plain object, on a mannequin in Dot's
// shop, would lose its bones and not move with the penguin any more. Worn is a prefab that is never loaded, it shows such
// models the way penguins wear them. The content checks name any model that is missing in it.
public static class WebGLMeshData
{
	public const string Worn = "Assets/Game/Avatar/Resources/WornModels.prefab";
	private const string Clothes = "Assets/Game/ItemCustomizer/Resources/Definitions/Equipment/";

	// Null, which a using block accepts, for any other platform.
	public static IDisposable LeaveOutUnused(BuildTarget target)
	{
		return target == BuildTarget.WebGL ? new Optimized() : null;
	}

	private sealed class Optimized : IDisposable
	{
		private readonly bool before = PlayerSettings.stripUnusedMeshComponents;

		public Optimized()
		{
			PlayerSettings.stripUnusedMeshComponents = true;
		}

		public void Dispose()
		{
			PlayerSettings.stripUnusedMeshComponents = before;
			// Unity may have saved the project settings during the build.
			AssetDatabase.SaveAssetIfDirty(Unsupported.GetSerializedAssetInterfaceSingleton("PlayerSettings"));
		}
	}

	// The clothing models that a scene or prefab in the player uses directly and that Worn doesn't have.
	public static string[] MissingInWorn()
	{
		HashSet<string> clothes = new HashSet<string>(AssetDatabase.FindAssets("t:ScriptableObject", new[] { Clothes.TrimEnd('/') }).Select(AssetDatabase.GUIDToAssetPath).SelectMany(path => AssetDatabase.GetDependencies(path, false)).Where(IsModel));
		IEnumerable<string> scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path);
		IEnumerable<string> prefabs = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }).Select(AssetDatabase.GUIDToAssetPath).Where(path => path.Contains("/Resources/") && path != Worn);
		HashSet<string> seen = new HashSet<string>(scenes.Concat(prefabs));
		Queue<string> open = new Queue<string>(seen);
		while (open.Count > 0)
		{
			foreach (string path in AssetDatabase.GetDependencies(open.Dequeue(), false))
			{
				// What uses a clothing definition dresses a penguin with it.
				if (!path.StartsWith(Clothes, StringComparison.Ordinal) && seen.Add(path))
				{
					open.Enqueue(path);
				}
			}
		}
		clothes.IntersectWith(seen);
		clothes.ExceptWith(AssetDatabase.GetDependencies(Worn, false));
		return clothes.OrderBy(path => path, StringComparer.Ordinal).ToArray();
	}

	private static bool IsModel(string path)
	{
		return path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase) || AssetDatabase.GetMainAssetTypeAtPath(path) == typeof(Mesh);
	}
}
