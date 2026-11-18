using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEngine;

// Online and Offline Addressables profiles, and the configuration of online-<area> groups.
// Online groups read their paths from two profile variables, so switching mode never edits a group.
// Everything here compares before it writes: a committed asset is only touched when a value really differs.
public static class ContentProfiles
{
	public const string Online = "Online";
	public const string Offline = "Offline";
	public const string BuildVar = "OnlineBuildPath";
	public const string LoadVar = "OnlineLoadPath";

	private const string GroupPrefix = "online-";
	private const string DefaultPlatform = "standalonelinux64";
	private static readonly Regex areaPattern = new Regex("^[a-z0-9][a-z0-9-]{0,39}$");

	public static bool ValidArea(string area)
	{
		return area != null && areaPattern.IsMatch(area);
	}

	public static string PackLabel(string area)
	{
		if (!ValidArea(area))
		{
			throw new ArgumentException("not a valid content area: " + area);
		}
		return "pack:" + area;
	}

	public static bool IsOnlineGroup(AddressableAssetGroup group)
	{
		return group != null && group.Name.StartsWith(GroupPrefix, StringComparison.Ordinal);
	}

	private static string OfflineBuildPath(string platform)
	{
		return Path.Combine(Application.dataPath, "StreamingAssets", "assetbundles", "generated", platform);
	}

	private static string OfflineLoadPath(string platform)
	{
		return "{UnityEngine.Application.streamingAssetsPath}/assetbundles/generated/" + platform;
	}

	private static string ProfileId(AddressableAssetSettings s, string name)
	{
		string id = s.profileSettings.GetProfileId(name);
		return string.IsNullOrEmpty(id) ? s.profileSettings.AddProfile(name, s.activeProfileId) : id;
	}

	private static void SetValue(AddressableAssetSettings s, string profileId, string variable, string value)
	{
		if (s.profileSettings.GetValueByName(profileId, variable) != value)
		{
			s.profileSettings.SetValue(profileId, variable, value);
		}
	}

	// Creates the two profiles and the two path variables. Online streams from the placeholder host (RemoteCatalogRedirect
	// rewrites it at runtime); Offline reads the same StreamingAssets folder the core groups use.
	public static void Ensure(AddressableAssetSettings s)
	{
		string online = ProfileId(s, Online);
		string offline = ProfileId(s, Offline);
		foreach (string variable in new[] { BuildVar, LoadVar })
		{
			if (!s.profileSettings.GetVariableNames().Contains(variable))
			{
				s.profileSettings.CreateValue(variable, "");
			}
		}
		SetValue(s, online, BuildVar, GenerateAddressables.RemoteBuildPath);
		SetValue(s, online, LoadVar, GenerateAddressables.RemoteLoadPath);
		SetValue(s, offline, BuildVar, OfflineBuildPath(DefaultPlatform));
		SetValue(s, offline, LoadVar, OfflineLoadPath(DefaultPlatform));
	}

	// Activates a profile. Offline's paths follow the platform being built (the folder names are lowercase).
	public static void Select(AddressableAssetSettings s, string mode, string platform)
	{
		if (mode != Online && mode != Offline)
		{
			throw new ArgumentException("unknown content profile: " + mode);
		}
		string id = ProfileId(s, mode);
		if (mode == Offline)
		{
			SetValue(s, id, BuildVar, OfflineBuildPath(platform));
			SetValue(s, id, LoadVar, OfflineLoadPath(platform));
		}
		if (s.activeProfileId != id)
		{
			s.activeProfileId = id;
		}
	}

	public static AddressableAssetGroup EnsureGroup(AddressableAssetSettings s, string area)
	{
		PackLabel(area);
		AddressableAssetGroup group = s.FindGroup(GroupPrefix + area);
		if (group == null)
		{
			group = s.CreateGroup(GroupPrefix + area, false, false, true, null, typeof(BundledAssetGroupSchema), typeof(ContentUpdateGroupSchema));
		}
		ConfigureOnlineGroup(s, group);
		return group;
	}

	public static void ConfigureOnlineGroup(AddressableAssetSettings s, AddressableAssetGroup group)
	{
		BundledAssetGroupSchema bundled = group.GetSchema<BundledAssetGroupSchema>() ?? group.AddSchema<BundledAssetGroupSchema>();
		ContentUpdateGroupSchema update = group.GetSchema<ContentUpdateGroupSchema>() ?? group.AddSchema<ContentUpdateGroupSchema>();
		if (bundled.BuildPath.GetName(s) != BuildVar) bundled.BuildPath.SetVariableByName(s, BuildVar);
		if (bundled.LoadPath.GetName(s) != LoadVar) bundled.LoadPath.SetVariableByName(s, LoadVar);
		if (bundled.BundleMode != BundledAssetGroupSchema.BundlePackingMode.PackTogether) bundled.BundleMode = BundledAssetGroupSchema.BundlePackingMode.PackTogether;
		if (bundled.BundleNaming != BundledAssetGroupSchema.BundleNamingStyle.AppendHash) bundled.BundleNaming = BundledAssetGroupSchema.BundleNamingStyle.AppendHash;
		if (bundled.Compression != BundledAssetGroupSchema.BundleCompressionMode.LZ4) bundled.Compression = BundledAssetGroupSchema.BundleCompressionMode.LZ4;
		if (bundled.UseAssetBundleCrc) bundled.UseAssetBundleCrc = false;
		if (bundled.UseAssetBundleCrcForCachedBundles) bundled.UseAssetBundleCrcForCachedBundles = false;
		// The request is aborted after this many seconds without receiving data, then retried: a stopped server can't hang a download.
		if (bundled.Timeout != 30) bundled.Timeout = 30;
		if (bundled.RetryCount != 2) bundled.RetryCount = 2;
		if (!update.StaticContent) update.StaticContent = true;
	}

	// One-off (and safe to repeat): creates the profiles and brings every group and both profiles to the form that is
	// committed, so a later build finds nothing to change. Ends with Offline selected, as a plain build expects.
	// Headless: Unity -batchmode -executeMethod ContentProfiles.EnsureAndSave
	[MenuItem("Iceberg/Content/Ensure Profiles")]
	public static void EnsureAndSave()
	{
		AddressableAssetSettings s = AddressableAssetSettingsDefaultObject.GetSettings(true);
		Ensure(s);
		foreach (string mode in new[] { Online, Offline })
		{
			Select(s, mode, DefaultPlatform);
			GenerateAddressables.ConfigureRemoteCatalog(s);
		}
		foreach (AddressableAssetGroup group in s.groups.Where(IsOnlineGroup))
		{
			ConfigureOnlineGroup(s, group);
		}
		AssetDatabase.SaveAssets();
		if (Application.isBatchMode)
		{
			EditorApplication.Exit(0);
		}
	}
}
