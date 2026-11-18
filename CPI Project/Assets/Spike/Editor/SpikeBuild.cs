// SPIKE (throwaway): headless build + PirateParty2018 move.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class SpikeBuild
{
	const string PirateRoot = "Assets/Game/World/Scenes/Events/PirateParty2018";
	const string GroupName = "CDN-pirateparty2018";

	public static void Build()
	{
		try
		{
			string outDir = Environment.GetEnvironmentVariable("SPIKE_OUT") ?? Path.GetFullPath(Path.Combine(Application.dataPath, "../../../CPI-Build-spike"));
			if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneLinux64)
			{
				EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, BuildTarget.StandaloneLinux64);
			}
			typeof(GenerateAddressables).GetMethod("BuildAllAddressables", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);
			GenerateManifest.GenerateManifestFile();
			AssetDatabase.SaveAssets();
			string[] scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
			Debug.Log("SPIKE: building " + scenes.Length + " scenes to " + outDir);
			BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
			{
				scenes = scenes,
				locationPathName = Path.Combine(outDir, "CPIsland.x86_64"),
				target = BuildTarget.StandaloneLinux64,
				options = BuildOptions.None,
			});
			Debug.Log("SPIKE: result " + report.summary.result + " size " + report.summary.totalSize + " errors " + report.summary.totalErrors);
			EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
		}
		catch (Exception e)
		{
			Debug.LogError("SPIKE: build failed: " + e);
			EditorApplication.Exit(1);
		}
	}

	public static void MovePirate()
	{
		try
		{
			string err = AssetDatabase.RenameAsset(PirateRoot + "/Resources", "AssetBundles");
			if (!string.IsNullOrEmpty(err)) throw new Exception(err);
			AssetDatabase.Refresh();
			string folder = PirateRoot + "/AssetBundles";

			AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.GetSettings(true);
			AddressableAssetGroup group = settings.FindGroup(GroupName) ?? settings.CreateGroup(GroupName, false, false, true, null, typeof(BundledAssetGroupSchema), typeof(ContentUpdateGroupSchema));
			BundledAssetGroupSchema b = group.GetSchema<BundledAssetGroupSchema>();
			b.BuildPath.SetVariableByName(settings, AddressableAssetSettings.kRemoteBuildPath);
			b.LoadPath.SetVariableByName(settings, AddressableAssetSettings.kRemoteLoadPath);
			b.BundleMode = BundledAssetGroupSchema.BundlePackingMode.PackTogether;
			b.BundleNaming = BundledAssetGroupSchema.BundleNamingStyle.AppendHash;
			b.Compression = BundledAssetGroupSchema.BundleCompressionMode.LZ4;
			b.UseAssetBundleCrc = false;
			b.UseAssetBundleCrcForCachedBundles = false;
			group.GetSchema<ContentUpdateGroupSchema>().StaticContent = true;

			int n = 0;
			foreach (string guid in AssetDatabase.FindAssets("", new[] { folder }))
			{
				string path = AssetDatabase.GUIDToAssetPath(guid);
				if (AssetDatabase.IsValidFolder(path)) continue;
				AddressableAssetEntry e = settings.CreateOrMoveEntry(guid, group, false, false);
				e.address = path.ToLowerInvariant();
				n++;
			}
			settings.SetDirty(AddressableAssetSettings.ModificationEvent.BatchModification, null, true, true);

			var scenes = EditorBuildSettings.scenes.Where(s => !s.path.StartsWith(PirateRoot + "/", StringComparison.Ordinal)).ToArray();
			Debug.Log("SPIKE: moved " + n + " entries; build scenes " + EditorBuildSettings.scenes.Length + " -> " + scenes.Length);
			EditorBuildSettings.scenes = scenes;
			AssetDatabase.SaveAssets();
			EditorApplication.Exit(0);
		}
		catch (Exception e)
		{
			Debug.LogError("SPIKE: move failed: " + e);
			EditorApplication.Exit(1);
		}
	}
}
