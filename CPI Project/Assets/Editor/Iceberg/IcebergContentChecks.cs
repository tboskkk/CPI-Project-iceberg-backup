using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Disney.Kelowna.Common;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEngine;

// Headless checks for the Iceberg content model and runtime (Plan B):
//   tools/iceberg-checks.sh IcebergContentChecks
// Passes only when the log says "CHECKS DONE failures=0". Failures are logged as "CHECK FAILED: ...".
public static class IcebergContentChecks
{
	private static int failures;

	private static void Check(bool ok, string what)
	{
		Debug.Log((ok ? "CHECK OK: " : "CHECK FAILED: ") + what);
		if (!ok) failures++;
	}

	private static bool Throws(Action action)
	{
		try { action(); return false; } catch (Exception) { return true; }
	}

	public static void Run()
	{
		try
		{
			ContentMode();
			Profiles();
			OnlineGroups();
			ManifestOnlineLines();
		}
		catch (Exception e)
		{
			Debug.LogException(e);
			failures++;
		}
		Debug.Log("CHECKS DONE failures=" + failures);
		EditorApplication.Exit(failures == 0 ? 0 : 1);
	}

	// client_info records which kind of build this is; only the exact word "online" means Online.
	private static void ContentMode()
	{
		ClientInfo info = ScriptableObject.CreateInstance<ClientInfo>();
		try
		{
			Check(string.IsNullOrEmpty(info.ContentMode), "a fresh client_info has no content mode");
			Check(!ClientInfo.IsOnlineMode(info.ContentMode), "an empty content mode is Offline");
			GenerateAddressables.StampClientInfo(new SerializedObject(info), "standalonelinux64", "1.17.2.1", "online");
			Check(info.ContentMode == "online", "stamping online sets contentMode online");
			Check(ClientInfo.IsOnlineMode(info.ContentMode), "online is Online");
			GenerateAddressables.StampClientInfo(new SerializedObject(info), "standalonelinux64", "1.17.2", "offline");
			Check(info.ContentMode == "offline", "stamping offline sets contentMode offline");
			Check(!ClientInfo.IsOnlineMode("Online") && !ClientInfo.IsOnlineMode("offline") && !ClientInfo.IsOnlineMode(null), "only the exact word online is Online");
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(info);
		}
	}

	private static bool Clean(AddressableAssetSettings settings, AddressableAssetGroup group)
	{
		AssetDatabase.SaveAssets();
		if (EditorUtility.IsDirty(settings)) return false;
		if (group != null && EditorUtility.IsDirty(group)) return false;
		if (group != null && group.Schemas.Any(schema => EditorUtility.IsDirty(schema))) return false;
		return true;
	}

	// Two profiles carry the online groups' paths: Online streams from the placeholder host, Offline reads StreamingAssets.
	private static void Profiles()
	{
		AddressableAssetSettings s = AddressableAssetSettingsDefaultObject.GetSettings(true);
		ContentProfiles.Ensure(s);
		var ps = s.profileSettings;
		Check(!string.IsNullOrEmpty(ps.GetProfileId(ContentProfiles.Online)) && !string.IsNullOrEmpty(ps.GetProfileId(ContentProfiles.Offline)), "both profiles exist");
		List<string> names = ps.GetVariableNames();
		Check(names.Contains(ContentProfiles.BuildVar) && names.Contains(ContentProfiles.LoadVar), "both online path variables exist");
		ContentProfiles.Select(s, ContentProfiles.Online, "standalonelinux64");
		string onlineId = ps.GetProfileId(ContentProfiles.Online);
		Check(s.activeProfileId == onlineId, "Select(Online) activates the Online profile");
		Check(ps.GetValueByName(onlineId, ContentProfiles.BuildVar) == "ServerData/[BuildTarget]", "Online build path is ServerData/[BuildTarget]");
		Check(ps.GetValueByName(onlineId, ContentProfiles.LoadVar) == "https://cdn.invalid/[BuildTarget]", "Online load path is the placeholder host");
		ContentProfiles.Select(s, ContentProfiles.Offline, "standalonelinux64");
		string offlineId = ps.GetProfileId(ContentProfiles.Offline);
		Check(s.activeProfileId == offlineId, "Select(Offline) activates the Offline profile");
		Check(ps.GetValueByName(offlineId, ContentProfiles.BuildVar) == System.IO.Path.Combine(Application.dataPath, "StreamingAssets", "assetbundles", "generated", "standalonelinux64"), "Offline build path is the local generated folder for the platform");
		Check(ps.GetValueByName(offlineId, ContentProfiles.LoadVar) == "{UnityEngine.Application.streamingAssetsPath}/assetbundles/generated/standalonelinux64", "Offline load path is StreamingAssets for the platform");
		ContentProfiles.Select(s, ContentProfiles.Offline, "android");
		Check(ps.GetValueByName(offlineId, ContentProfiles.LoadVar).EndsWith("/generated/android"), "Offline paths follow the platform");
		Check(Clean(s, null), "a second Ensure and Select leave nothing dirty");
		ContentProfiles.Ensure(s);
		ContentProfiles.Select(s, ContentProfiles.Offline, "android");
		Check(Clean(s, null), "Ensure and Select only write values that differ");
		// Leave the committed asset as it was found.
		ContentProfiles.Select(s, ContentProfiles.Offline, "standalonelinux64");
		AssetDatabase.SaveAssets();
	}

	private static void OnlineGroups()
	{
		AddressableAssetSettings s = AddressableAssetSettingsDefaultObject.GetSettings(true);
		ContentProfiles.Ensure(s);
		Check(ContentProfiles.ValidArea("homescreen") && ContentProfiles.ValidArea("event-pirateparty2018") && ContentProfiles.ValidArea("a"), "good area names are valid");
		Check(!ContentProfiles.ValidArea("Bad_Name") && !ContentProfiles.ValidArea("") && !ContentProfiles.ValidArea(null) && !ContentProfiles.ValidArea("-lead") && !ContentProfiles.ValidArea(new string('a', 41)), "bad area names are refused");
		Check(ContentProfiles.PackLabel("homescreen") == "pack:homescreen", "pack label is pack:<area>");
		Check(Throws(() => ContentProfiles.PackLabel("Bad_Name")), "a bad area has no pack label");
		AddressableAssetGroup group = null;
		try
		{
			group = ContentProfiles.EnsureGroup(s, "selftest");
			Check(group != null && group.Name == "online-selftest", "EnsureGroup creates online-<area>");
			Check(ContentProfiles.IsOnlineGroup(group) && !ContentProfiles.IsOnlineGroup(s.DefaultGroup), "IsOnlineGroup tells online from core groups");
			BundledAssetGroupSchema b = group.GetSchema<BundledAssetGroupSchema>();
			ContentUpdateGroupSchema u = group.GetSchema<ContentUpdateGroupSchema>();
			Check(b.BuildPath.GetName(s) == ContentProfiles.BuildVar && b.LoadPath.GetName(s) == ContentProfiles.LoadVar, "build and load paths reference the profile variables, not literals");
			Check(u.StaticContent, "static content");
			Check(!b.UseAssetBundleCrc && !b.UseAssetBundleCrcForCachedBundles, "bundle CRC off (both flags)");
			Check(b.BundleMode == BundledAssetGroupSchema.BundlePackingMode.PackTogether && b.BundleNaming == BundledAssetGroupSchema.BundleNamingStyle.AppendHash, "PackTogether and AppendHash");
			Check(b.Compression == BundledAssetGroupSchema.BundleCompressionMode.LZ4, "LZ4");
			Check(b.Timeout == 30 && b.RetryCount == 2, "a stalled request times out after 30 s idle and is retried twice (no hang)");
			Check(ContentProfiles.EnsureGroup(s, "selftest") == group, "EnsureGroup is idempotent");
			Check(Clean(s, group), "a second EnsureGroup leaves nothing dirty");
			Check(Throws(() => ContentProfiles.EnsureGroup(s, "Bad_Name")), "a bad area creates no group");
			MethodInfo local = typeof(GenerateAddressables).GetMethod("ConfigureLocalGroups", BindingFlags.NonPublic | BindingFlags.Static);
			local.Invoke(null, new object[] { s, new List<AddressableAssetGroup>(s.groups), "standalonelinux64" });
			Check(b.BuildPath.GetName(s) == ContentProfiles.BuildVar && b.LoadPath.GetName(s) == ContentProfiles.LoadVar, "the local group configuration leaves online groups alone");
		}
		finally
		{
			if (group != null) s.RemoveGroup(group);
		}
	}

	// An online group's entries get bundle lines (never dl=res, which would route to the www-bundle device and hang);
	// core groups keep the line they always had.
	private static void ManifestOnlineLines()
	{
		const string platform = "standalonelinux64";
		AddressableAssetSettings s = AddressableAssetSettingsDefaultObject.GetSettings(true);
		ContentProfiles.Ensure(s);
		AddressableAssetGroup online = null, core = null;
		try
		{
			Directory.CreateDirectory("Assets/IcebergTest/AssetBundles");
			Directory.CreateDirectory("Assets/IcebergTest/Resources");
			File.WriteAllText("Assets/IcebergTest/AssetBundles/a.txt", "a");
			File.WriteAllText("Assets/IcebergTest/AssetBundles/c.txt", "c");
			File.WriteAllText("Assets/IcebergTest/Resources/b.txt", "b");
			File.WriteAllText("Assets/IcebergTest/Resources/d.txt", "d");
			AssetDatabase.Refresh();
			online = ContentProfiles.EnsureGroup(s, "selftest");
			core = s.CreateGroup("selftest-core.sa.unity3d.txt", false, false, true, null, typeof(BundledAssetGroupSchema), typeof(ContentUpdateGroupSchema));
			AddressableAssetEntry onlineEntry = s.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID("Assets/IcebergTest/AssetBundles/a.txt"), online, false, false);
			AddressableAssetEntry coreEntry = s.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID("Assets/IcebergTest/AssetBundles/c.txt"), core, false, false);
			s.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID("Assets/IcebergTest/Resources/b.txt"), online, false, false);
			s.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID("Assets/IcebergTest/Resources/d.txt"), core, false, false);

			List<string> lines = GenerateManifest.EntryLines(onlineEntry, platform);
			Check(lines.Count == 1, "an online entry yields exactly one line (got " + lines.Count + ")");
			Check(lines.Count == 1 && lines[0] == GenerateManifest.BuildBundleAssetLine("Assets/IcebergTest/AssetBundles/a.txt", "assetbundles/generated/" + platform + "/online-selftest"), "the online line is the bundle line keyed by the path after AssetBundles/ and bound to online-<area>'s bundle");
			Check(lines.Count == 1 && lines[0].StartsWith("asset:a?dl=bundle:sa-bundle&"), "the online line is asset:<key>?dl=bundle:sa-bundle&...");
			Check(!lines.Any(l => l.Contains("dl=res")), "no dl=res line for an online entry");
			List<string> coreLines = GenerateManifest.EntryLines(coreEntry, platform);
			Check(coreLines.Count == 1 && coreLines[0] == GenerateManifest.BuildBundleAssetLine("Assets/IcebergTest/AssetBundles/c.txt", "assetbundles/generated/" + platform + "/selftest-core.sa.unity3d"), "a core group's line is unchanged");
			Check(GenerateManifest.IsOnlineAsset(s, AssetDatabase.AssetPathToGUID("Assets/IcebergTest/Resources/b.txt")), "an online asset still under a Resources folder is recognised, so it gets no dl=res line");
			Check(!GenerateManifest.IsOnlineAsset(s, AssetDatabase.AssetPathToGUID("Assets/IcebergTest/Resources/d.txt")), "a core asset under Resources keeps its dl=res line");
			Check(!GenerateManifest.IsOnlineAsset(s, AssetDatabase.AssetPathToGUID("Assets/Editor/Iceberg/IcebergContentChecks.cs")), "an asset in no group is not online");
		}
		finally
		{
			if (online != null) s.RemoveGroup(online);
			if (core != null) s.RemoveGroup(core);
			AssetDatabase.DeleteAsset("Assets/IcebergTest");
		}
	}
}
