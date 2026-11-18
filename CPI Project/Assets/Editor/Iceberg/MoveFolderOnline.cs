using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Build.AnalyzeRules;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;

public sealed class MoveReport
{
	// Assets put into the online group by this call (already-correct entries aren't counted).
	public int Moved;
	// Scenes taken out of Build Settings.
	public List<string> RemovedScenes = new List<string>();
	// "<file>:<line>: <code>" for each Resources.Load call whose path resolved into the moved folder.
	public List<string> ResourcesLoadCalls = new List<string>();
	// Addressables "Check Duplicate Bundle Dependencies" results that involve the new online group (only when asked for).
	public List<string> Duplicates = new List<string>();

	public override string ToString()
	{
		StringBuilder text = new StringBuilder();
		text.AppendLine("Moved " + Moved + " assets.");
		text.AppendLine("Scenes removed from Build Settings: " + RemovedScenes.Count);
		foreach (string scene in RemovedScenes) text.AppendLine("  " + scene);
		text.AppendLine("Resources.Load calls that no longer resolve: " + ResourcesLoadCalls.Count);
		foreach (string call in ResourcesLoadCalls) text.AppendLine("  " + call);
		text.AppendLine("Duplicated between core and online bundles: " + Duplicates.Count);
		foreach (string duplicate in Duplicates) text.AppendLine("  " + duplicate);
		return text.ToString();
	}
}

// Moves a folder's Resources content into an online-<area> Addressables group (spec 3.3). Re-runnable: after an upstream
// merge re-adds files under the old Resources path, running it again moves just those and reports what changed.
public static class MoveFolderOnline
{
	private static readonly Regex loadCall = new Regex("Resources\\.Load(?:All|Async)?\\s*(?:<[^>()]*>)?\\s*\\(\\s*\"([^\"]+)\"");

	public static MoveReport Move(string folder, string area, IEnumerable<string> sourceFilesToScan, bool analyzeDuplicates = false)
	{
		ContentProfiles.PackLabel(area);
		folder = (folder ?? "").Replace('\\', '/').TrimEnd('/');
		if (!folder.StartsWith("Assets/", StringComparison.Ordinal))
		{
			throw new ArgumentException("the folder must be inside Assets: " + folder);
		}
		string resources = folder + "/Resources";
		string bundles = folder + "/AssetBundles";
		bool hasResources = AssetDatabase.IsValidFolder(resources);
		bool hasBundles = AssetDatabase.IsValidFolder(bundles);
		if (!hasResources && !hasBundles)
		{
			throw new ArgumentException(folder + " has no Resources or AssetBundles folder");
		}

		MoveReport report = new MoveReport();
		AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.GetSettings(true);
		if (hasResources)
		{
			report.ResourcesLoadCalls.AddRange(FindResourcesLoadCalls(resources, sourceFilesToScan ?? Enumerable.Empty<string>()));
			MoveContents(resources, bundles, hasBundles);
		}

		AddressableAssetGroup group = ContentProfiles.EnsureGroup(settings, area);
		string label = ContentProfiles.PackLabel(area);
		if (!settings.GetLabels().Contains(label))
		{
			settings.AddLabel(label);
		}
		HashSet<string> sceneGuids = new HashSet<string>();
		foreach (string guid in AssetDatabase.FindAssets("", new[] { bundles }))
		{
			string path = AssetDatabase.GUIDToAssetPath(guid);
			if (AssetDatabase.IsValidFolder(path))
			{
				continue;
			}
			if (path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase))
			{
				sceneGuids.Add(guid);
			}
			string address = path.ToLowerInvariant();
			AddressableAssetEntry entry = settings.FindAssetEntry(guid);
			if (entry != null && entry.parentGroup == group && entry.address == address && entry.labels.Contains(label))
			{
				continue;
			}
			entry = settings.CreateOrMoveEntry(guid, group, false, false);
			if (entry == null)
			{
				Debug.LogWarning("Not addressable, left where it is: " + path);
				continue;
			}
			entry.address = address;
			entry.SetLabel(label, true, false, false);
			report.Moved++;
		}
		settings.SetDirty(AddressableAssetSettings.ModificationEvent.BatchModification, null, true, true);

		List<EditorBuildSettingsScene> kept = new List<EditorBuildSettingsScene>();
		foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
		{
			bool moved = scene.path.StartsWith(bundles + "/", StringComparison.Ordinal) || scene.path.StartsWith(resources + "/", StringComparison.Ordinal) || sceneGuids.Contains(scene.guid.ToString());
			if (moved) report.RemovedScenes.Add(scene.path);
			else kept.Add(scene);
		}
		if (report.RemovedScenes.Count > 0)
		{
			EditorBuildSettings.scenes = kept.ToArray();
		}
		AssetDatabase.SaveAssets();

		if (analyzeDuplicates)
		{
			try
			{
				foreach (AnalyzeRule.AnalyzeResult result in new CheckBundleDupeDependencies().RefreshAnalysis(settings))
				{
					if (result.resultName.IndexOf("online-" + area, StringComparison.OrdinalIgnoreCase) >= 0)
					{
						report.Duplicates.Add(result.resultName);
					}
				}
			}
			catch (Exception e)
			{
				report.Duplicates.Add("duplicate analysis failed: " + e.Message);
			}
		}
		return report;
	}

	// Scenes-only variant for folders that are not under a Resources folder (the classic minigames): every scene under
	// <folder> becomes addressable in online-<area> where it is (nothing is renamed), leaves Build Settings, and Addressables
	// pulls in the dependencies. A scene already in another online group is left alone and noted in Duplicates.
	public static MoveReport MoveScenes(string folder, string area)
	{
		string label = ContentProfiles.PackLabel(area);
		folder = (folder ?? "").Replace('\\', '/').TrimEnd('/');
		if (!folder.StartsWith("Assets/", StringComparison.Ordinal) || !AssetDatabase.IsValidFolder(folder))
		{
			throw new ArgumentException("the folder must be an existing folder inside Assets: " + folder);
		}
		MoveReport report = new MoveReport();
		AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.GetSettings(true);
		AddressableAssetGroup group = ContentProfiles.EnsureGroup(settings, area);
		if (!settings.GetLabels().Contains(label))
		{
			settings.AddLabel(label);
		}
		HashSet<string> sceneGuids = new HashSet<string>();
		foreach (string guid in AssetDatabase.FindAssets("t:Scene", new[] { folder }))
		{
			string path = AssetDatabase.GUIDToAssetPath(guid);
			AddressableAssetEntry entry = settings.FindAssetEntry(guid);
			if (entry != null && entry.parentGroup != group && entry.parentGroup.Name.StartsWith("online-", StringComparison.Ordinal))
			{
				report.Duplicates.Add("already in " + entry.parentGroup.Name + ", left alone: " + path);
				continue;
			}
			sceneGuids.Add(guid);
			string address = path.ToLowerInvariant();
			if (entry != null && entry.parentGroup == group && entry.address == address && entry.labels.Contains(label))
			{
				continue;
			}
			entry = settings.CreateOrMoveEntry(guid, group, false, false);
			if (entry == null)
			{
				Debug.LogWarning("Not addressable, left where it is: " + path);
				sceneGuids.Remove(guid);
				continue;
			}
			entry.address = address;
			entry.SetLabel(label, true, false, false);
			report.Moved++;
		}
		settings.SetDirty(AddressableAssetSettings.ModificationEvent.BatchModification, null, true, true);

		List<EditorBuildSettingsScene> kept = new List<EditorBuildSettingsScene>();
		foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
		{
			if (sceneGuids.Contains(scene.guid.ToString())) report.RemovedScenes.Add(scene.path);
			else kept.Add(scene);
		}
		if (report.RemovedScenes.Count > 0)
		{
			EditorBuildSettings.scenes = kept.ToArray();
		}
		AssetDatabase.SaveAssets();
		return report;
	}

	// Headless twin of the window. The report is logged between MOVE REPORT markers.
	//   Unity -batchmode -nographics -quit -projectPath <proj> -executeMethod MoveFolderOnline.MoveFromArgs -folder Assets/... -area <area> [-duplicates] -logFile <log>
	public static void MoveFromArgs()
	{
		try
		{
			string[] args = Environment.GetCommandLineArgs();
			string folder = ArgumentAfter(args, "-folder");
			string area = ArgumentAfter(args, "-area");
			string[] sources = Directory.GetFiles(Application.dataPath, "*.cs", SearchOption.AllDirectories);
			MoveReport report = Move(folder, area, sources, args.Contains("-duplicates"));
			Debug.Log("MOVE REPORT\n" + report + "END MOVE REPORT");
			EditorApplication.Exit(0);
		}
		catch (Exception e)
		{
			Debug.LogError("Move failed: " + e);
			EditorApplication.Exit(1);
		}
	}

	private static string ArgumentAfter(string[] args, string name)
	{
		int index = Array.IndexOf(args, name);
		if (index < 0 || index + 1 >= args.Length)
		{
			throw new ArgumentException("missing argument " + name);
		}
		return args[index + 1];
	}

	// The whole folder when AssetBundles doesn't exist yet (GUIDs are kept); otherwise file by file into the existing one.
	private static void MoveContents(string resources, string bundles, bool bundlesExist)
	{
		if (!bundlesExist)
		{
			Fail(AssetDatabase.MoveAsset(resources, bundles), resources);
			return;
		}
		foreach (string guid in AssetDatabase.FindAssets("", new[] { resources }))
		{
			string path = AssetDatabase.GUIDToAssetPath(guid);
			if (AssetDatabase.IsValidFolder(path))
			{
				continue;
			}
			string target = bundles + path.Substring(resources.Length);
			EnsureFolder(Path.GetDirectoryName(target).Replace('\\', '/'));
			Fail(AssetDatabase.MoveAsset(path, target), path);
		}
		bool onlyMetaLeft = Directory.GetFiles(resources, "*", SearchOption.AllDirectories).All(file => file.EndsWith(".meta", StringComparison.Ordinal));
		if (onlyMetaLeft)
		{
			AssetDatabase.DeleteAsset(resources);
		}
		else
		{
			Debug.LogWarning(resources + " still holds files Unity doesn't import; it was left in place.");
		}
	}

	private static void Fail(string error, string path)
	{
		if (!string.IsNullOrEmpty(error))
		{
			throw new InvalidOperationException("Could not move " + path + ": " + error);
		}
	}

	private static void EnsureFolder(string assetFolder)
	{
		if (AssetDatabase.IsValidFolder(assetFolder))
		{
			return;
		}
		string parent = Path.GetDirectoryName(assetFolder).Replace('\\', '/');
		EnsureFolder(parent);
		AssetDatabase.CreateFolder(parent, Path.GetFileName(assetFolder));
	}

	// Resources.Load("a/b") finds Resources/a/b.<any extension>; LoadAll("a") finds everything under Resources/a/.
	private static List<string> FindResourcesLoadCalls(string resources, IEnumerable<string> sourceFiles)
	{
		HashSet<string> keys = new HashSet<string>();
		foreach (string guid in AssetDatabase.FindAssets("", new[] { resources }))
		{
			string path = AssetDatabase.GUIDToAssetPath(guid);
			if (AssetDatabase.IsValidFolder(path))
			{
				continue;
			}
			string relative = path.Substring(resources.Length + 1);
			keys.Add(Path.ChangeExtension(relative, null).ToLowerInvariant());
		}
		List<string> calls = new List<string>();
		foreach (string file in sourceFiles)
		{
			string[] lines = File.ReadAllLines(file);
			for (int i = 0; i < lines.Length; i++)
			{
				foreach (Match match in loadCall.Matches(lines[i]))
				{
					string literal = match.Groups[1].Value.Trim('/').ToLowerInvariant();
					if (keys.Contains(literal) || keys.Any(key => key.StartsWith(literal + "/", StringComparison.Ordinal)))
					{
						calls.Add(file + ":" + (i + 1) + ": " + lines[i].Trim());
					}
				}
			}
		}
		return calls;
	}
}

public class MoveFolderOnlineWindow : EditorWindow
{
	private string folder = "Assets/Game/World/Scenes/Events/PirateParty2018";
	private string area = "event-pirateparty2018";
	private bool analyzeDuplicates = true;
	private string result = "";
	private Vector2 scroll;

	[MenuItem("Iceberg/Content/Move Folder Online")]
	private static void Open()
	{
		GetWindow<MoveFolderOnlineWindow>("Move Folder Online");
	}

	private void OnGUI()
	{
		EditorGUILayout.HelpBox("Renames <folder>/Resources to AssetBundles and puts the assets in the online-<area> group. Commit first: this changes many files.", MessageType.Info);
		folder = EditorGUILayout.TextField("Folder (holds a Resources folder)", folder);
		area = EditorGUILayout.TextField("Area (online-<area>)", area);
		analyzeDuplicates = EditorGUILayout.Toggle("Check duplicates (slow)", analyzeDuplicates);
		if (GUILayout.Button("Move online"))
		{
			try
			{
				string[] sources = Directory.GetFiles(Application.dataPath, "*.cs", SearchOption.AllDirectories);
				result = MoveFolderOnline.Move(folder, area, sources, analyzeDuplicates).ToString();
			}
			catch (Exception e)
			{
				result = "Failed: " + e.Message;
			}
		}
		if (GUILayout.Button("Move scenes only (no Resources folder)"))
		{
			try
			{
				result = MoveFolderOnline.MoveScenes(folder, area).ToString();
			}
			catch (Exception e)
			{
				result = "Failed: " + e.Message;
			}
		}
		scroll = EditorGUILayout.BeginScrollView(scroll);
		EditorGUILayout.SelectableLabel(result, EditorStyles.textArea, GUILayout.ExpandHeight(true));
		EditorGUILayout.EndScrollView();
	}
}
