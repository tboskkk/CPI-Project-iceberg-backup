using System;
using System.Collections.Generic;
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
}
