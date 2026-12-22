using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Disney.Kelowna.Common;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;

// The classic minigames' own assets live in Assets/ClassicMiniGames/Online/<Game> and are reached through one MinigameAssetList
// per game, in the game's pack. Run Update after adding, moving or removing a file there; the content checks say when it is due.
public static class MinigameAssetLists
{
	public const string Root = "Assets/ClassicMiniGames/Online";

	public static readonly string[] Games = { "BeanCounter", "HydroHopper", "IceFishing", "JetpackReboot", "Pizzatron", "PuffleRescue", "PuffleRoundup", "SmoothieSmash", "SushiDrop", "SystemDefender" };

	public static string AreaOf(string game)
	{
		return "mg-" + game.ToLowerInvariant();
	}

	public static string ListPath(string game)
	{
		return Root + "/" + game + ".asset";
	}

	public static List<MinigameAssetList.Item> Collect(string game)
	{
		List<MinigameAssetList.Item> items = new List<MinigameAssetList.Item>();
		foreach (string path in AssetDatabase.FindAssets("", new[] { Root + "/" + game }).Distinct().Select(AssetDatabase.GUIDToAssetPath).Where(path => !AssetDatabase.IsValidFolder(path)).Distinct().OrderBy(path => path, StringComparer.Ordinal))
		{
			List<UnityEngine.Object> assets = new List<UnityEngine.Object> { AssetDatabase.LoadMainAssetAtPath(path) };
			assets.AddRange(AssetDatabase.LoadAllAssetRepresentationsAtPath(path).OfType<Sprite>().Cast<UnityEngine.Object>());
			items.Add(new MinigameAssetList.Item { Path = Path.ChangeExtension(path.Substring(Root.Length + 1), null), Assets = assets.ToArray() });
		}
		return items;
	}

	[MenuItem("Iceberg/Content/Update Minigame Asset Lists")]
	public static void Update()
	{
		AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.GetSettings(true);
		foreach (string game in Games)
		{
			MinigameAssetList list = AssetDatabase.LoadAssetAtPath<MinigameAssetList>(ListPath(game));
			if (list == null)
			{
				list = ScriptableObject.CreateInstance<MinigameAssetList>();
				AssetDatabase.CreateAsset(list, ListPath(game));
			}
			list.Items = Collect(game);
			EditorUtility.SetDirty(list);
			string label = ContentProfiles.PackLabel(AreaOf(game));
			AddressableAssetGroup group = ContentProfiles.EnsureGroup(settings, AreaOf(game));
			if (!settings.GetLabels().Contains(label)) settings.AddLabel(label);
			AddressableAssetEntry entry = settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID(ListPath(game)), group, false, false);
			entry.address = MinigameAssets.ListAddress(AreaOf(game));
			entry.SetLabel(label, true, false, false);
			EditorUtility.SetDirty(group);
			Debug.Log("Minigame assets: " + game + ", " + list.Items.Count + " files");
		}
		settings.SetDirty(AddressableAssetSettings.ModificationEvent.BatchModification, null, true, true);
		AssetDatabase.SaveAssets();
	}
}
