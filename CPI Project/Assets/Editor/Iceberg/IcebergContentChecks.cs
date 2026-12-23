using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using ClubPenguin;
using ClubPenguin.UI;
using Disney.Kelowna.Common;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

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
			ManifestUniqueKeys();
			OverlayInput();
			OverlayDirectInput();
			BakedServerMapping();
			BakedServerStamp();
			BakedServerRuntime();
			ShipContentVersion();
			ManifestOrientationKeys();
			ManifestOrientationPerPlatform();
			TitleScreenPacks();
			MoveFolder();
			ScenesOnlyMove();
			LoadFeedback();
			MinigameScenesOnline();
			MinigameVideosOnWeb();
			MinigameVideosLeftOut();
			IntroVideoLeftOut();
			PartyScenesOnline();
			RoomPacksOnline();
			WebMeshData();
			SceneAudioPolicyChecks();
			MusicPacksOnline();
			WebCompressionChoice();
			ShadersDrawOnWeb();
			SceneRouting();
			CallSitesUseLoader();
			RequiredPacks();
			UpdateFlow();
			BootCarriesLaunchStep();
			FailingOperation();
			SettingsRows();
			PacksJsonFormat();
			PacksMeasure();
			FinalReviewFixes();
			LeavesSettingsAsFound();
			SwapSafety();
			RoomBeforeDecorations();
			StalledDownloads();
		}
		catch (Exception e)
		{
			Debug.LogException(e);
			failures++;
		}
		Debug.Log("CHECKS DONE failures=" + failures);
		if (Application.isBatchMode) EditorApplication.Exit(failures == 0 ? 0 : 1);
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
	// One ship gives every platform the same content version (the server takes a base only when all platforms agree).
	private static void ShipContentVersion()
	{
		const string given = "0123456789abcdef0123456789abcdef01234567";
		Check(GenerateManifest.ContentVersionFor(given, "1795000000") == given, "a given content version is used as is");
		string fromTime = GenerateManifest.ContentVersionFor(null, "1795000000");
		Check(fromTime != null && System.Text.RegularExpressions.Regex.IsMatch(fromTime, "^[0-9a-f]{40}$") && fromTime == GenerateManifest.ContentVersionFor(null, "1795000000") && fromTime != GenerateManifest.ContentVersionFor(null, "1795000001"), "with none given it is the SHA-1 of the timestamp, as before");
		Check(Throws(() => GenerateManifest.ContentVersionFor("ABC", "1")) && Throws(() => GenerateManifest.ContentVersionFor(given.ToUpperInvariant(), "1")), "a malformed content version is refused");
		string a = GenerateManifest.ShipContentVersion("1.17.2.1", "2026-11-19T06:00:00.0000000Z");
		Check(System.Text.RegularExpressions.Regex.IsMatch(a, "^[0-9a-f]{40}$") && a == GenerateManifest.ShipContentVersion("1.17.2.1", "2026-11-19T06:00:00.0000000Z"), "a ship's content version is 40 hex and the same for the same job");
		Check(a != GenerateManifest.ShipContentVersion("1.17.2.1", "2026-11-19T06:00:01.0000000Z") && a != GenerateManifest.ShipContentVersion("1.17.2.2", "2026-11-19T06:00:00.0000000Z"), "different jobs or versions get different content versions");
	}

	private static void BakedServerRuntime()
	{
		Func<string, string, bool, bool> allowed = (mode, url, menu) =>
		{
			ClientInfo info = ScriptableObject.CreateInstance<ClientInfo>();
			try
			{
				info.ContentMode = mode;
				info.ServerUrl = url;
				info.DebugMenu = menu;
				return ClientInfo.DebugMenuAllowed(info);
			}
			finally
			{
				UnityEngine.Object.DestroyImmediate(info);
			}
		};
		Check(!allowed("online", "https://a.b", false), "a release Online build (server baked, no debug menu) has no debug menu");
		Check(allowed("online", "https://a.b", true), "an Online build with the debug menu keeps it");
		Check(allowed("online", "", false), "an Online build without a baked server keeps today's debug menu");
		Check(allowed("offline", "https://a.b", false), "an Offline build keeps today's debug menu");
		Check(ClientInfo.DebugMenuAllowed(null), "no client_info keeps today's debug menu");

		string tweaker = File.ReadAllText("Assets/Game/Scripts/ClubPenguin/InitTweakerAction.cs");
		int gate = tweaker.IndexOf("ClientInfo.DebugMenuAllowed(", StringComparison.Ordinal);
		Check(gate >= 0 && gate < tweaker.IndexOf("LogManager.Set", StringComparison.Ordinal), "the Tweaker init checks the build's debug-menu switch before it starts");
		Check(File.ReadAllText("Assets/Game/Scripts/ClubPenguin/UI/TweakerButton.cs").Contains("DebugMenuAllowed"), "the settings debug button hides when the build has no debug menu");
		string settings = File.ReadAllText("Assets/Game/Scripts/ClubPenguin/GameSettings.cs");
		int apply = settings.IndexOf("BakedServer.Apply(", StringComparison.Ordinal);
		Check(apply > settings.IndexOf("CPWebsiteAPIServicehost = new CacheableType", StringComparison.Ordinal) && apply > 0, "GameSettings applies the baked server after its network values exist");
	}

	private static void BakedServerStamp()
	{
		ClientInfo info = ScriptableObject.CreateInstance<ClientInfo>();
		try
		{
			GenerateAddressables.StampClientInfo(new SerializedObject(info), "standalonelinux64", "1.17.2.1", "online", "https://a.b", false);
			Check(info.ServerUrl == "https://a.b" && info.DebugMenu == false, "an Online stamp records the server URL and the debug-menu flag");
			GenerateAddressables.StampClientInfo(new SerializedObject(info), "standalonelinux64", "1.17.2.1", "online", "http://a.b", true);
			Check(info.ServerUrl == "http://a.b" && info.DebugMenu, "the debug-menu flag is stamped when on");
			GenerateAddressables.StampClientInfo(new SerializedObject(info), "standalonelinux64", "1.17.2", "offline", "https://a.b", true);
			Check(info.ServerUrl == "" && info.DebugMenu == false, "an Offline stamp records no server and no debug-menu flag");
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(info);
		}
		string tmp = Path.Combine(Path.GetTempPath(), "iceberg-baked-check");
		Check(Throws(() => IcebergBuild.BuildPlayer("online", "StandaloneLinux64", tmp, null, false)), "an Online build without a server URL is refused");
		Check(Throws(() => IcebergBuild.BuildPlayer("online", "StandaloneLinux64", tmp, "http://a.b", false)), "an Online build with http and no debug menu is refused");
		Check(IcebergBuild.InsecureHttpFor("online", "http://a.b") && !IcebergBuild.InsecureHttpFor("online", "https://a.b") && !IcebergBuild.InsecureHttpFor("offline", "http://a.b"), "insecure HTTP is allowed only for an Online build with an http server URL");
		// The state guard restores files on disk only; the in-memory PlayerSettings must be put back by the build itself.
		InsecureHttpOption before = PlayerSettings.insecureHttpOption;
		InsecureHttpOption inside = before;
		IcebergBuild.WithInsecureHttp(true, () => { inside = PlayerSettings.insecureHttpOption; });
		Check(inside == InsecureHttpOption.AlwaysAllowed && PlayerSettings.insecureHttpOption == before, "insecure HTTP is allowed during the build and put back after it");
		Check(Throws(() => IcebergBuild.WithInsecureHttp(true, () => { throw new InvalidOperationException("build failed"); })) && PlayerSettings.insecureHttpOption == before, "a failed build still puts the insecure-HTTP setting back");
		IcebergBuild.WithInsecureHttp(false, () => { inside = PlayerSettings.insecureHttpOption; });
		Check(inside == before, "a build that doesn't need insecure HTTP leaves the setting as it was");
	}

	private static void BakedServerMapping()
	{
		BakedServerValues a = BakedServer.Map("https://iceberg.luneorpg.com/");
		Check(a != null && a.CPAPIServicehost == "https://iceberg.luneorpg.com" && a.GuestControllerHostUrl == a.CPAPIServicehost && a.GuestControllerCDNUrl == a.CPAPIServicehost && a.MixAPIHostUrl == a.CPAPIServicehost && a.CDN == a.CPAPIServicehost, "an https URL maps every web value to the URL without its trailing slash");
		Check(a != null && a.GameServerHost == "iceberg.luneorpg.com", "the game server host is the URL's host name");
		BakedServerValues b = BakedServer.Map("http://172.16.1.202:3055");
		Check(b != null && b.MixAPIHostUrl == "http://172.16.1.202:3055" && b.GameServerHost == "172.16.1.202", "an http URL with a port keeps the port on web values, not on the game server host");
		BakedServerValues c = BakedServer.Map("https://Iceberg.Example.com:8443");
		Check(c != null && c.GameServerHost == "iceberg.example.com" && c.CDN.EndsWith(":8443"), "an uppercase host is lowercased and an explicit port is kept");
		foreach (string bad in new[] { null, "", "iceberg.luneorpg.com", "ftp://x.y", "https://x.y/path", "https://x.y/?a=1", "https://x.y/#f" })
		{
			Check(BakedServer.Map(bad) == null, "Map refuses " + (bad ?? "null"));
		}
		string httpOff = BakedServer.UrlError("http://x.y", false);
		Check(httpOff != null && httpOff.Contains("https"), "http with the debug menu off is refused, naming https");
		Check(BakedServer.UrlError("http://x.y", true) == null && BakedServer.UrlError("https://x.y", false) == null, "http with the menu on and https with it off are accepted");
		BakedServerValues current = new BakedServerValues { MixAPIHostUrl = "https://old", GameServerHost = "localhost", CPAPIServicehost = "", GuestControllerHostUrl = "", GuestControllerCDNUrl = "", CDN = "" };
		BakedServerValues baked = BakedServer.Map("https://new.example");
		BakedServerValues over = BakedServer.Apply(current, baked, true);
		Check(over.MixAPIHostUrl == "https://new.example" && over.GameServerHost == "new.example" && over.CDN == "https://new.example" && over.CPAPIServicehost == "https://new.example", "overwrite replaces stale values with the baked ones");
		BakedServerValues fill = BakedServer.Apply(current, baked, false);
		Check(fill.MixAPIHostUrl == "https://old" && fill.GameServerHost == "localhost" && fill.CPAPIServicehost == "https://new.example" && fill.GuestControllerHostUrl == "https://new.example" && fill.GuestControllerCDNUrl == "https://new.example" && fill.CDN == "https://new.example", "fill-empty keeps set values and fills the empty ones");
		Check(BakedServer.Apply(current, null, true) == current, "no baked values leaves the current ones as they are");
	}

	private static void OverlayDirectInput()
	{
		// Retry/Continue must work even when the boot EventSystem's module has no usable actions: the overlay hit-tests the
		// mouse itself (screen pixels, origin bottom-left) and also takes R / C from the keyboard.
		Rect retry = new Rect(100, 100, 200, 80), cont = new Rect(400, 100, 200, 80);
		Check(ContentUpdateOverlay.ButtonAt(new Vector2(150, 130), retry, cont) == ContentUpdateOverlay.Choice.Retry, "a click inside the Retry rectangle is Retry");
		Check(ContentUpdateOverlay.ButtonAt(new Vector2(500, 150), retry, cont) == ContentUpdateOverlay.Choice.Continue, "a click inside the Continue rectangle is Continue");
		Check(ContentUpdateOverlay.ButtonAt(new Vector2(350, 130), retry, cont) == ContentUpdateOverlay.Choice.None, "a click between the buttons is nothing");
		Check(ContentUpdateOverlay.ButtonAt(new Vector2(99, 130), retry, cont) == ContentUpdateOverlay.Choice.None, "a click just outside is nothing");
		Check(ContentUpdateOverlay.ButtonAt(new Vector2(100, 100), retry, cont) == ContentUpdateOverlay.Choice.Retry, "the rectangle's own corner counts");
	}

	private static void OverlayInput()
	{
		// The launch overlay's Retry/Continue need a live EventSystem with an input module; the launch step must not rely on
		// whatever the boot scene happens to have enabled at that moment.
		foreach (UnityEngine.EventSystems.EventSystem old in UnityEngine.Object.FindObjectsByType<UnityEngine.EventSystems.EventSystem>(FindObjectsInactive.Include))
		{
			Check(false, "precondition: no EventSystem in the open scene (found " + old.name + ")");
			return;
		}
		GameObject made = ContentUpdateOverlay.EnsureEventSystem();
		Check(made != null && made.GetComponent<UnityEngine.EventSystems.EventSystem>() != null, "with no EventSystem, the overlay creates one");
		Check(made != null && made.GetComponent<UnityEngine.EventSystems.BaseInputModule>() != null, "the created EventSystem has an input module");
		Check(made != null && made.GetComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>() != null, "the module is the Input System one (the project uses the new input only)");
		Check(ContentUpdateOverlay.EnsureEventSystem() == null, "when one already exists, none is created");
		if (made != null) UnityEngine.Object.DestroyImmediate(made);
	}

	private static void ManifestUniqueKeys()
	{
		// Two online packs can hold same-named assets (Holiday and Halloween both have UnlitDynamicObjectNoFOG.mat); the
		// runtime manifest is keyed by that name and throws on the second line, so the generator keeps the first per key.
		const string a = "asset:unlitdynamicobjectnofog?dl=bundle:sa-bundle&x=mat&b=assetbundles/generated/p/online-event-holiday&p=x";
		const string b = "asset:unlitdynamicobjectnofog?dl=bundle:sa-bundle&x=mat&b=assetbundles/generated/p/online-event-halloween&p=y";
		const string other = "asset:other?dl=bundle:sa-bundle&x=mat&b=assetbundles/generated/p/online-event-holiday&p=x";
		const string bundle = "bundle:assetbundles/generated/p/online-event-holiday?d=&p=0";
		HashSet<string> seen = new HashSet<string>();
		List<string> kept = GenerateManifest.UniqueKeyLines(new[] { a, other, b, bundle, bundle }, seen, out int dropped);
		Check(kept.Count == 4 && kept[0] == a && kept[1] == other && kept[2] == bundle && kept[3] == bundle, "the first line per asset key is kept in order; bundle lines pass through untouched");
		Check(dropped == 1, "exactly the second same-key line is reported dropped");
		Check(GenerateManifest.UniqueKeyLines(new[] { b }, seen, out int dropped2).Count == 0 && dropped2 == 1, "the key set carries across calls (a later pack's duplicate is dropped too)");
		Check(GenerateManifest.UniqueKeyLines(new[] { "asset:x?dl=res&x=mat", "asset:x?dl=res&x=mat" }, new HashSet<string>(), out int d3).Count == 1 && d3 == 1, "an identical repeated line collapses to one");
	}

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

	// Move Folder Online renames <folder>/Resources to AssetBundles (GUIDs and keys unchanged), puts the assets in
	// online-<area> with address = lowercased path and label pack:<area>, takes the scenes out of Build Settings,
	// and reports Resources.Load calls that would no longer resolve. Re-running moves whatever was re-added.
	private static void MoveFolder()
	{
		const string root = "Assets/IcebergTest/Area";
		AddressableAssetSettings s = AddressableAssetSettingsDefaultObject.GetSettings(true);
		ContentProfiles.Ensure(s);
		EditorBuildSettingsScene[] originalScenes = EditorBuildSettings.scenes;
		string tempDir = Path.Combine(Path.GetTempPath(), "iceberg-move-" + Guid.NewGuid().ToString("N"));
		try
		{
			Directory.CreateDirectory(root + "/Resources/Scenes");
			File.WriteAllText(root + "/Resources/a.txt", "a");
			Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
			EditorSceneManager.SaveScene(scene, root + "/Resources/Scenes/s.unity");
			AssetDatabase.Refresh();
			string aGuid = AssetDatabase.AssetPathToGUID(root + "/Resources/a.txt");
			string sGuid = AssetDatabase.AssetPathToGUID(root + "/Resources/Scenes/s.unity");
			EditorBuildSettings.scenes = originalScenes.Concat(new[] { new EditorBuildSettingsScene(root + "/Resources/Scenes/s.unity", true) }).ToArray();
			Directory.CreateDirectory(tempDir);
			string source = Path.Combine(tempDir, "Loader.cs");
			File.WriteAllText(source, "class L {\nvoid M() { Resources.Load(\"Scenes/s\"); }\nvoid N() { Resources.Load<Texture>(\"Elsewhere/x\"); }\n}\n");

			// Nothing is touched when the request is bad.
			File.WriteAllText(root + "/Resources/c.txt", "c");
			AssetDatabase.Refresh();
			Check(Throws(() => MoveFolderOnline.Move(root, "Bad_Area", new[] { source })), "a bad area is refused");
			Check(File.Exists(root + "/Resources/c.txt") && s.FindGroup("online-Bad_Area") == null, "a refused move changes nothing");
			Check(Throws(() => MoveFolderOnline.Move("Assets/IcebergTest/NoSuchFolder", "selftest", new[] { source })), "a folder with no Resources or AssetBundles is refused");
			AssetDatabase.DeleteAsset(root + "/Resources/c.txt");

			MoveReport report = MoveFolderOnline.Move(root, "selftest", new[] { source });
			Check(!Directory.Exists(root + "/Resources") && File.Exists(root + "/AssetBundles/a.txt") && File.Exists(root + "/AssetBundles/Scenes/s.unity"), "Resources became AssetBundles");
			Check(AssetDatabase.GUIDToAssetPath(aGuid) == root + "/AssetBundles/a.txt" && AssetDatabase.GUIDToAssetPath(sGuid) == root + "/AssetBundles/Scenes/s.unity", "GUIDs are unchanged");
			Check(report.Moved == 2, "Moved counts the two assets (got " + report.Moved + ")");
			foreach (string guid in new[] { aGuid, sGuid })
			{
				AddressableAssetEntry entry = s.FindAssetEntry(guid);
				string path = AssetDatabase.GUIDToAssetPath(guid);
				Check(entry != null && entry.parentGroup.Name == "online-selftest", "the asset is in online-selftest: " + path);
				Check(entry != null && entry.address == path.ToLowerInvariant() && entry.labels.Contains("pack:selftest"), "address is the lowercased path with label pack:selftest: " + path);
			}
			Check(s.FindAssetEntry(aGuid) != null && GenerateManifest.EntryLines(s.FindAssetEntry(aGuid), "standalonelinux64")[0].StartsWith("asset:a?dl=bundle:sa-bundle&"), "the key for a.txt is still a");
			Check(s.FindAssetEntry(sGuid) != null && GenerateManifest.EntryLines(s.FindAssetEntry(sGuid), "standalonelinux64")[0].StartsWith("asset:scenes/s?dl=bundle:sa-bundle&"), "the key for the scene is still scenes/s");
			Check(EditorBuildSettings.scenes.All(sc => !sc.path.StartsWith("Assets/IcebergTest/")), "the scene is out of Build Settings");
			Check(report.RemovedScenes.Count == 1, "the report lists the removed scene");
			Check(report.ResourcesLoadCalls.Count == 1 && report.ResourcesLoadCalls[0].Contains("Loader.cs:2") && report.ResourcesLoadCalls[0].Contains("Scenes/s"), "one Resources.Load call is reported, with file and line");
			Check(!report.ResourcesLoadCalls.Any(c => c.Contains("Elsewhere")), "a Resources.Load that resolves elsewhere is not reported");

			// An upstream merge puts a file back under the old path: moving again takes just that file.
			Directory.CreateDirectory(root + "/Resources");
			File.WriteAllText(root + "/Resources/b.txt", "b");
			AssetDatabase.Refresh();
			MoveReport again = MoveFolderOnline.Move(root, "selftest", new[] { source });
			Check(again.Moved == 1 && File.Exists(root + "/AssetBundles/b.txt") && !Directory.Exists(root + "/Resources"), "a re-run moves only what was re-added (Moved=" + again.Moved + ")");
			Check(s.FindAssetEntry(AssetDatabase.AssetPathToGUID(root + "/AssetBundles/b.txt")) != null && s.FindAssetEntry(aGuid).parentGroup.Name == "online-selftest", "the re-added file is online and earlier entries are untouched");
		}
		finally
		{
			AddressableAssetGroup group = s.FindGroup("online-selftest");
			if (group != null) s.RemoveGroup(group);
			s.RemoveLabel("pack:selftest");
			EditorBuildSettings.scenes = originalScenes;
			AssetDatabase.DeleteAsset("Assets/IcebergTest");
			if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
		}
	}

	// MoveScenes puts every scene of a folder into online-<area> without renaming anything, takes the scenes out of
	// Build Settings, and is idempotent; a bad area changes nothing and a scene already in another online group is left alone.
	private static void ScenesOnlyMove()
	{
		const string root = "Assets/IcebergTest/Mg";
		AddressableAssetSettings s = AddressableAssetSettingsDefaultObject.GetSettings(true);
		ContentProfiles.Ensure(s);
		EditorBuildSettingsScene[] originalScenes = EditorBuildSettings.scenes;
		try
		{
			Directory.CreateDirectory(root);
			Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
			EditorSceneManager.SaveScene(scene, root + "/A.unity");
			EditorSceneManager.SaveScene(scene, root + "/B.unity");
			File.WriteAllText(root + "/tex.txt", "t");
			AssetDatabase.Refresh();
			string aGuid = AssetDatabase.AssetPathToGUID(root + "/A.unity");
			string bGuid = AssetDatabase.AssetPathToGUID(root + "/B.unity");
			EditorBuildSettings.scenes = originalScenes.Concat(new[] { new EditorBuildSettingsScene(root + "/A.unity", true), new EditorBuildSettingsScene(root + "/B.unity", true) }).ToArray();

			Check(Throws(() => MoveFolderOnline.MoveScenes(root, "Bad_Area")), "scenes-only: a bad area is refused");
			Check(s.FindGroup("online-Bad_Area") == null && EditorBuildSettings.scenes.Count(sc => sc.path.StartsWith(root)) == 2, "scenes-only: a refused move changes nothing");
			Check(Throws(() => MoveFolderOnline.MoveScenes("Assets/IcebergTest/NoSuchFolder", "mgtest")), "scenes-only: a missing folder is refused");

			MoveReport report = MoveFolderOnline.MoveScenes(root, "mgtest");
			Check(report.Moved == 2, "scenes-only: Moved counts the two scenes (got " + report.Moved + ")");
			Check(File.Exists(root + "/A.unity") && File.Exists(root + "/B.unity") && AssetDatabase.GUIDToAssetPath(aGuid) == root + "/A.unity", "scenes-only: nothing is renamed, GUIDs unchanged");
			foreach (string guid in new[] { aGuid, bGuid })
			{
				AddressableAssetEntry entry = s.FindAssetEntry(guid);
				string path = AssetDatabase.GUIDToAssetPath(guid);
				Check(entry != null && entry.parentGroup.Name == "online-mgtest" && entry.address == path.ToLowerInvariant() && entry.labels.Contains("pack:mgtest"), "scenes-only: group, address and label are set: " + path);
			}
			Check(s.FindAssetEntry(AssetDatabase.AssetPathToGUID(root + "/tex.txt")) == null, "scenes-only: a non-scene file is not made addressable by hand");
			Check(EditorBuildSettings.scenes.All(sc => !sc.path.StartsWith(root)) && report.RemovedScenes.Count == 2, "scenes-only: both scenes are out of Build Settings and listed");
			Check(MoveFolderOnline.MoveScenes(root, "mgtest").Moved == 0, "scenes-only: a re-run moves nothing");

			// A scene that already lives in another online group is reported and left there.
			EditorSceneManager.SaveScene(scene, root + "/C.unity");
			AssetDatabase.Refresh();
			AddressableAssetGroup other = ContentProfiles.EnsureGroup(s, "mgother");
			s.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID(root + "/C.unity"), other, false, false);
			MoveReport third = MoveFolderOnline.MoveScenes(root, "mgtest");
			Check(third.Moved == 0 && s.FindAssetEntry(AssetDatabase.AssetPathToGUID(root + "/C.unity")).parentGroup.Name == "online-mgother", "scenes-only: a scene in another online group is left alone");
		}
		finally
		{
			foreach (string name in new[] { "online-mgtest", "online-mgother" })
			{
				AddressableAssetGroup group = s.FindGroup(name);
				if (group != null) s.RemoveGroup(group);
			}
			s.RemoveLabel("pack:mgtest");
			s.RemoveLabel("pack:mgother");
			EditorBuildSettings.scenes = originalScenes;
			AssetDatabase.DeleteAsset("Assets/IcebergTest");
		}
	}

	// A classic minigame start is a button handler: it can't wait, but a scene that has to be downloaded must show progress,
	// and one that can't be downloaded must fail soft (a popup, the current scene stays). In-build scenes behave as before.
	private static readonly string[] minigameCallSites =
	{
		"ClassicMiniGames/Scripts/ClassicMiniGames/LoadLevelOnClick.cs",
		"ClassicMiniGames/Scripts/ClassicMiniGames/MinigameFramework/MinigameManager.cs",
		"ClassicMiniGames/Scripts/ClassicMiniGames/BeanCounter/mg_bc_GameController.cs",
		"ClassicMiniGames/Scripts/ClassicMiniGames/IceFishing/mg_if_GameController.cs",
		"ClassicMiniGames/Scripts/ClassicMiniGames/JetpackReboot/mg_jr_GameController.cs",
		"ClassicMiniGames/Scripts/ClassicMiniGames/Pizzatron/mg_pt_GameController.cs",
		"ClassicMiniGames/Scripts/ClassicMiniGames/PuffleRoundup/mg_pr_GameController.cs",
		"ClassicMiniGames/Scripts/ClassicMiniGames/SmoothieSmash/mg_ss_GameController.cs"
	};

	private static void LoadFeedback()
	{
		Check(ContentSceneLoader.FeedbackText(0.425f, false) == "Downloading 42%", "feedback text rounds down: " + ContentSceneLoader.FeedbackText(0.425f, false));
		Check(ContentSceneLoader.FeedbackText(1f, false) == "Downloading 100%", "feedback text at 100%");
		Check(ContentSceneLoader.FeedbackText(-0.5f, false) == "Downloading 0%" && ContentSceneLoader.FeedbackText(7f, false) == "Downloading 100%", "feedback text clamps");
		Check(ContentSceneLoader.FeedbackText(0f, true) == "Couldn't download content" && ContentSceneLoader.FeedbackText(0.5f, true) == ContentSceneLoader.DownloadFailedText, "a failed load says Couldn't download content");
		int scenes = UnityEngine.SceneManagement.SceneManager.sceneCount;
		ContentSceneOperation missing = null;
		bool threw = Throws(() => missing = ContentSceneLoader.LoadWithFeedback("NoSuchScene_" + Guid.NewGuid().ToString("N")));
		Check(!threw && missing != null && missing.IsDone && missing.Failed, "a scene in no catalog completes failed without throwing");
		Check(UnityEngine.SceneManagement.SceneManager.sceneCount == scenes, "a failed load leaves the open scenes alone");
		Check(Throws(() => ContentSceneLoader.LoadWithFeedback(null)) == false, "a null scene name does not throw");
		Regex oldCall = new Regex("ContentSceneLoader\\s*\\.\\s*Load\\s*\\(");
		foreach (string relative in minigameCallSites)
		{
			string path = Path.Combine(Application.dataPath, relative);
			string text = File.Exists(path) ? File.ReadAllText(path) : "";
			Check(text.Length > 0 && !oldCall.IsMatch(text) && text.Contains("ContentSceneLoader.LoadWithFeedback("), "minigame start uses LoadWithFeedback: " + relative);
		}
	}

	// The six classic minigames are on demand: both scenes of each are addressable in online-mg-<game>, out of Build Settings, and
	// each scene name resolves to exactly one key (a clash would make the loader refuse it). Their Resources folder stays embedded:
	// the games read it with plain Resources.Load/LoadAll and computed paths.
	private static void MinigameScenesOnline()
	{
		string[][] games =
		{
			new[] { "mg-beancounter", "mg_bc_LoadScene", "mg_bc_GameScene" },
			new[] { "mg-icefishing", "mg_if_LoadScene", "mg_if_GameScene" },
			new[] { "mg-jetpackreboot", "mg_jr_LoadScene", "mg_jr_GameScene" },
			new[] { "mg-pizzatron", "mg_pt_LoadScene", "mg_pt_GameScene" },
			new[] { "mg-puffleroundup", "mg_pr_LoadScene", "mg_pr_GameScene" },
			new[] { "mg-smoothiesmash", "mg_ss_LoadScene", "mg_ss_GameScene" },
			new[] { "mg-sushidrop", "mg_sd_LoadScene", "mg_sd_GameScene" },
			new[] { "mg-pufflerescue", "mg_pres_LoadScene", "mg_pres_GameScene" },
			new[] { "mg-hydrohopper", "mg_hh_LoadScene", "mg_hh_GameScene" },
			new[] { "mg-systemdefender", "mg_sdef_LoadScene", "mg_sdef_GameScene" }
		};
		AddressableAssetSettings s = AddressableAssetSettingsDefaultObject.GetSettings(true);
		List<string> keys = new List<string>();
		foreach (AddressableAssetGroup group in s.groups)
		{
			if (group != null) keys.AddRange(group.entries.Select(e => e.address));
		}
		foreach (string[] game in games)
		{
			AddressableAssetGroup group = s.FindGroup("online-" + game[0]);
			Check(group != null, "minigame group exists: online-" + game[0]);
			for (int i = 1; i < game.Length; i++)
			{
				string address = ContentSceneLoader.PickAddress(game[i], keys);
				string guid = address == null ? null : AssetDatabase.AssetPathToGUID(address.EndsWith(".unity") ? FindScenePath(game[i]) : "");
				AddressableAssetEntry entry = string.IsNullOrEmpty(guid) ? null : s.FindAssetEntry(guid);
				Check(address != null && entry != null && group != null && entry.parentGroup == group && entry.labels.Contains("pack:" + game[0]), "scene resolves to one key in its own pack: " + game[i]);
				Check(!EditorBuildSettings.scenes.Any(sc => Path.GetFileNameWithoutExtension(sc.path) == game[i]), "scene is out of Build Settings: " + game[i]);
			}
		}
		Check(EditorBuildSettings.scenes.Any(sc => Path.GetFileNameWithoutExtension(sc.path) == "ClassicMiniGames"), "the ClassicMiniGames hub scene stays in Build Settings");
		Check(AssetDatabase.IsValidFolder("Assets/ClassicMiniGames/Resources/ScreenElements") && AssetDatabase.IsValidFolder("Assets/ClassicMiniGames/Resources/Screens"), "the screens the minigames share stay embedded");
		MinigameAssetChecks(games.Select(game => game[0]).ToArray());
	}

	// Each game's own assets are out of Resources and in one list, in the game's pack, that is up to date and answers like
	// Resources did.
	private static void MinigameAssetChecks(string[] areas)
	{
		Check(MinigameAssetLists.Games.Select(MinigameAssetLists.AreaOf).OrderBy(a => a, StringComparer.Ordinal).SequenceEqual(areas.OrderBy(a => a, StringComparer.Ordinal)), "every minigame pack has an asset list");
		AddressableAssetSettings s = AddressableAssetSettingsDefaultObject.GetSettings(true);
		foreach (string game in MinigameAssetLists.Games)
		{
			Check(!AssetDatabase.IsValidFolder("Assets/ClassicMiniGames/Resources/" + game), "no minigame assets are embedded: " + game);
			MinigameAssetList list = AssetDatabase.LoadAssetAtPath<MinigameAssetList>(MinigameAssetLists.ListPath(game));
			AddressableAssetEntry entry = s.FindAssetEntry(AssetDatabase.AssetPathToGUID(MinigameAssetLists.ListPath(game)));
			string area = MinigameAssetLists.AreaOf(game);
			Check(list != null && entry != null && entry.address == MinigameAssets.ListAddress(area) && entry.parentGroup.Name == "online-" + area && entry.labels.Contains("pack:" + area), "the asset list is in its pack: " + game);
			if (list == null) continue;
			List<MinigameAssetList.Item> now = MinigameAssetLists.Collect(game);
			bool same = now.Count > 0 && now.Count == list.Items.Count;
			for (int i = 0; same && i < now.Count; i++)
			{
				same = now[i].Path == list.Items[i].Path && now[i].Assets.SequenceEqual(list.Items[i].Assets) && now[i].Assets.All(asset => asset != null);
			}
			Check(same, "the asset list is up to date (Iceberg/Content/Update Minigame Asset Lists): " + game);
		}
		MinigameAssetList rescue = AssetDatabase.LoadAssetAtPath<MinigameAssetList>(MinigameAssetLists.ListPath("PuffleRescue"));
		MinigameAssetList jetpack = AssetDatabase.LoadAssetAtPath<MinigameAssetList>(MinigameAssetLists.ListPath("JetpackReboot"));
		if (rescue == null || jetpack == null) return;
		Check(rescue.Find<Sprite>("pufflerescue/MG_PRES_life_empty") != null && rescue.Find<Sprite>("PuffleRescue/mg_pres_life") == null && rescue.Find<GameObject>("PuffleRescue/mg_pres_life_empty") == null, "a minigame asset is found by path and type");
		Check(jetpack.FindAll<TextAsset>("JetpackReboot/Levels/forest/").Count > 0 && jetpack.FindAll<TextAsset>("JetpackReboot/Levels/fore").Count == 0, "a minigame folder is found whole");
	}

	// Web builds play the minigames' videos from files next to the page: every video the games ask for must be copied there.
	private static void MinigameVideosOnWeb()
	{
		string[] asked = { "PuffleRescue/Intros/mg_pres_intro_Cave", "PuffleRescue/Intros/mg_pres_intro_Ice", "PuffleRescue/Intros/mg_pres_intro_Underwater", "SystemDefender/mg_sdef_Transition" };
		string temp = Path.Combine(Path.GetTempPath(), "iceberg-videos-" + Guid.NewGuid().ToString("N"));
		try
		{
			WebGLMinigameVideos.CopyTo(temp);
			string[] copied = Directory.GetFiles(temp, "*", SearchOption.AllDirectories).Select(file => file.Replace('\\', '/')).OrderBy(file => file, StringComparer.Ordinal).ToArray();
			string[] expected = asked.Select(path => MinigameFramework.MinigameVideo.WebUrl(temp, path).Replace('\\', '/')).OrderBy(file => file, StringComparer.Ordinal).ToArray();
			Check(copied.SequenceEqual(expected), "a web build gets every minigame video at its URL (" + copied.Length + " files)");
		}
		finally
		{
			if (Directory.Exists(temp)) Directory.Delete(temp, true);
		}
	}

	// A web build plays the intro from its own file, so the copy in Resources is left out while it is built, and put back.
	private static void IntroVideoLeftOut()
	{
		Func<bool> embedded = () => Resources.Load<UnityEngine.Video.VideoClip>("IntroVideo/IntroVideo") != null;
		string file = WebGLIntroVideo.Folder + "/IntroVideo.webm";
		string guid = AssetDatabase.AssetPathToGUID(file);
		using (WebGLIntroVideo.LeaveOut(BuildTarget.StandaloneWindows64))
		{
			Check(embedded(), "a desktop build keeps the intro video in Resources");
		}
		using (WebGLIntroVideo.LeaveOut(BuildTarget.WebGL))
		{
			Check(!embedded() && File.Exists(WebGLIntroVideo.Aside + "/IntroVideo.webm"), "a web build leaves the intro video out of Resources");
		}
		Check(embedded() && File.Exists(file) && AssetDatabase.AssetPathToGUID(file) == guid && !AssetDatabase.IsValidFolder(WebGLIntroVideo.Aside), "the intro video is put back after a web build");
		string game = File.ReadAllText(Path.Combine(Application.dataPath, "Scripts/Video/ClubPenguin/Video/Video.cs"));
		int web = game.IndexOf("#if UNITY_WEBGL && !UNITY_EDITOR", StringComparison.Ordinal);
		Check(web >= 0 && game.IndexOf("ResolveClip(", web, StringComparison.Ordinal) > game.IndexOf("#else", web, StringComparison.Ordinal), "the web player never asks for the copy in Resources");
	}

	// The web packs leave those videos out, other platforms keep them, and the lists are put back afterwards.
	private static void MinigameVideosLeftOut()
	{
		string[] lists = { MinigameAssetLists.ListPath("PuffleRescue"), MinigameAssetLists.ListPath("SystemDefender") };
		Func<int> videos = () => AssetDatabase.GetDependencies(lists, true).Count(path => path.EndsWith(".webm", StringComparison.OrdinalIgnoreCase));
		Func<int> all = () => AssetDatabase.GetDependencies(lists, true).Length;
		byte[][] before = lists.Select(File.ReadAllBytes).ToArray();
		int videosBefore = videos(), allBefore = all();
		using (WebGLPackVideos.LeaveOut(BuildTarget.StandaloneWindows64))
		{
			Check(videosBefore == 4 && videos() == 4, "desktop packs keep the 4 minigame videos");
		}
		using (WebGLPackVideos.LeaveOut(BuildTarget.WebGL))
		{
			Check(videos() == 0 && all() == allBefore - 4, "web packs leave out the videos and nothing else");
		}
		Check(videos() == 4 && lists.Select(File.ReadAllBytes).Zip(before, (now, then) => now.SequenceEqual(then)).All(same => same), "the asset lists are put back after a web build");
		Check(AssetDatabase.LoadAssetAtPath<MinigameAssetList>(lists[1]).Find<UnityEngine.Video.VideoClip>("SystemDefender/mg_sdef_Transition") != null, "and so are the loaded ones");
	}

	// Party scenes are on demand: none is left in Build Settings, each resolves to one key in an online-event pack, and the party
	// catalog lists the pack for every party (or phase of it) whose date switches the scene on, so the server knows it is needed.
	private static void PartyScenesOnline()
	{
		const string events = "Assets/Game/World/Scenes/Events/";
		List<string> embedded = EditorBuildSettings.scenes.Where(sc => sc.enabled && sc.path.StartsWith(events, StringComparison.Ordinal)).Select(sc => sc.path).ToList();
		Check(embedded.Count == 0, "no party scene is in Build Settings (" + string.Join(", ", embedded) + ")");

		Dictionary<string, AddressableAssetEntry> scenes = new Dictionary<string, AddressableAssetEntry>();
		foreach (AddressableAssetGroup group in AddressableAssetSettingsDefaultObject.GetSettings(true).groups.Where(g => g != null))
		{
			foreach (AddressableAssetEntry entry in group.entries.Where(e => e.address.EndsWith(".unity", StringComparison.OrdinalIgnoreCase)))
			{
				scenes[entry.address] = entry;
			}
		}
		PartyCatalog catalog = PartyCatalog.Load();
		HashSet<string> inBuild = new HashSet<string>(EditorBuildSettings.scenes.Where(sc => sc.enabled).Select(sc => Path.GetFileNameWithoutExtension(sc.path)), StringComparer.OrdinalIgnoreCase);
		int found = 0;
		foreach (string guid in AssetDatabase.FindAssets("t:SceneDefinition"))
		{
			SceneDefinition definition = AssetDatabase.LoadAssetAtPath<SceneDefinition>(AssetDatabase.GUIDToAssetPath(guid));
			if (definition == null || definition.AdditiveSceneOverrides == null) continue;
			foreach (AdditiveSceneOverride over in definition.AdditiveSceneOverrides)
			{
				foreach (string sceneName in over.AdditiveScenes)
				{
					if (inBuild.Contains(sceneName)) continue;
					string address = ContentSceneLoader.PickAddress(sceneName, scenes.Keys);
					if (address == null)
					{
						Debug.Log("PARTY SCENE MISSING: " + sceneName + " (date " + over.DateDefinitionKey.Id + ") is not in the build or any pack");
						continue;
					}
					found++;
					string label = "pack:" + scenes[address].parentGroup.Name.Substring("online-".Length);
					Check(scenes[address].labels.Contains(label), "party scene has its pack's label: " + sceneName);
					PartyEntry party = catalog.parties.FirstOrDefault(p => p.id == over.DateDefinitionKey.Id || p.phases.Any(ph => ph.id == over.DateDefinitionKey.Id));
					if (party != null) Check(party.packs.Contains(label), "party " + party.id + " " + party.name + " lists " + label + " for " + sceneName);
				}
			}
		}
		Check(found > 0, "party scenes were found in the scene definitions (" + found + ")");
	}

	private static string FindScenePath(string sceneName)
	{
		string[] guids = AssetDatabase.FindAssets(sceneName + " t:Scene");
		foreach (string guid in guids)
		{
			string path = AssetDatabase.GUIDToAssetPath(guid);
			if (Path.GetFileNameWithoutExtension(path) == sceneName) return path;
		}
		return "";
	}

	// Room music must never hold the room hostage: the scene audio load is waited on briefly, then the room goes on with the
	// embedded fallback track and the real prefab replaces it when (if) it arrives. Nothing plays twice, and a late result for a
	// room the player already left is dropped.
	private static void SceneAudioPolicyChecks()
	{
		Check(SceneAudioPolicy.Decide(false, true) == SceneAudioStep.Skip, "no scene definition: no scene audio");
		Check(SceneAudioPolicy.Decide(true, false) == SceneAudioStep.Skip, "audio key not in the manifest: no scene audio");
		Check(SceneAudioPolicy.Decide(true, true) == SceneAudioStep.Load, "key in the manifest: load it");
		float wait = SceneAudioPolicy.FallbackAfterSeconds;
		Check(wait > 0f && wait <= 1f, "the fallback wait is short but not zero: " + wait);
		Check(!SceneAudioPolicy.ShouldStartFallback(0f, false, false, false), "fast load: no fallback at the start");
		Check(!SceneAudioPolicy.ShouldStartFallback(wait - 0.01f, false, false, false), "fast load: no fallback just under the wait");
		Check(SceneAudioPolicy.ShouldStartFallback(wait, false, false, false), "slow load: fallback at the wait");
		Check(!SceneAudioPolicy.ShouldStartFallback(wait * 10f, false, false, true), "the fallback never starts twice");
		Check(!SceneAudioPolicy.ShouldStartFallback(wait * 10f, true, false, false), "loaded: no fallback");
		Check(SceneAudioPolicy.ShouldStartFallback(0f, false, true, false), "failed: fallback at once");
		Check(!SceneAudioPolicy.ShouldStartFallback(0f, false, true, true), "failed with the fallback already playing: stays at one");
		Check(SceneAudioPolicy.ShouldKeepResult(true), "a result for the room the player is in is kept");
		Check(!SceneAudioPolicy.ShouldKeepResult(false), "a result for a room the player already left is dropped");
		Check(SceneAudioPolicy.StarterRoomFor("Town") == "Town" && SceneAudioPolicy.StarterRoomFor("MtBlizzard") == SceneAudioPolicy.DefaultStarterRoom && SceneAudioPolicy.StarterRoomFor(null) == SceneAudioPolicy.DefaultStarterRoom, "a hub has its own starter, other rooms share one");
		foreach (string room in SceneAudioPolicy.StarterRooms)
		{
			GameObject starter = Resources.Load<GameObject>(SceneAudioPolicy.FallbackResourceFor(room));
			Check(starter != null, "the starter is embedded: " + room);
			if (starter == null) continue;
			Fabric.AudioComponent[] songs = starter.GetComponentsInChildren<Fabric.AudioComponent>(true);
			Check(songs.Length > 0 && songs.All(song => song.GetComponents<Fabric.EventListener>().Any(listener => listener._eventName == SceneAudioPolicy.FallbackEventFor(room))), "every song of the starter answers its event: " + room);
			string[] clips = AssetDatabase.GetDependencies(AssetDatabase.GetAssetPath(starter), true).Where(path => AssetDatabase.GetMainAssetTypeAtPath(path) == typeof(AudioClip)).ToArray();
			Check(clips.Length == songs.Length, "the starter carries only its own songs: " + room + " (" + clips.Length + " clips, " + songs.Length + " songs)");
		}
		MissedAudioChecks();
		string text = File.ReadAllText(Path.Combine(Application.dataPath, "Game/Scripts/ClubPenguin/SceneTransitionService.cs"));
		Check(text.Contains("SceneAudioPolicy.Decide(") && text.Contains("SceneAudioPolicy.ShouldStartFallback(") && text.Contains("SceneAudioPolicy.ShouldKeepResult("), "SceneTransitionService uses the policy");
	}

	// What a room asked to play while its audio was downloading is started once the audio is there: looping music, ambience and
	// mixes, in order, once each, and not what has been stopped since or belongs to an object that is gone.
	private static void MissedAudioChecks()
	{
		GameObject a = new GameObject("missed a"), b = new GameObject("missed b");
		try
		{
			Func<string, Fabric.EventAction, GameObject, Fabric.Event> make = (name, action, parent) => new Fabric.Event { _eventName = name, EventAction = action, parentGameObject = parent };
			MissedRoomAudio missed = new MissedRoomAudio();
			List<string> posted = new List<string>();
			missed.Record(make("MUS/Town/DJCadence", Fabric.EventAction.PlaySound, a));
			missed.Record(make("SFX/Door", Fabric.EventAction.PlaySound, a));
			missed.Record(make("MUS/Quest/Stinger/Win", Fabric.EventAction.PlaySound, a));
			missed.Record(make("AMB/Water", Fabric.EventAction.PlaySound, a));
			missed.Record(make("AMB/Water", Fabric.EventAction.PlaySound, b));
			missed.Record(make("AMB/Water", Fabric.EventAction.PlaySound, b));
			missed.Record(make("AMB/Crowd", Fabric.EventAction.PlaySound, a));
			missed.Record(make("AMB/Crowd", Fabric.EventAction.StopSound, a));
			Fabric.Event reused = make("MUS/Town/Frankys", Fabric.EventAction.PlaySound, null);
			missed.Record(reused);
			reused._eventName = "MUS/Changed";
			UnityEngine.Object.DestroyImmediate(b);
			missed.Replay(e => posted.Add(e._eventName));
			Check(string.Join(",", posted) == "MUS/Town/DJCadence,AMB/Water,MUS/Town/Frankys", "missed room audio is replayed as it should be: " + string.Join(",", posted));
			posted.Clear();
			missed.Replay(e => posted.Add(e._eventName));
			Check(posted.Count == 0 && missed.Count == 0, "missed room audio is replayed once");
			Check(MissedRoomAudio.IsMissed("MUS/Town/DJCadence", Fabric.EventStatus.Failed_No_Listeners) && !MissedRoomAudio.IsMissed("MUS/Town/DJCadence", Fabric.EventStatus.Handled) && MissedRoomAudio.IsMissed("MIX/MusicWorldOff", Fabric.EventStatus.Handled), "only unheard events and the world music mix count as missed");
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(a);
			if (b != null) UnityEngine.Object.DestroyImmediate(b);
		}
	}

	// Music packs: the heavy areas live in online-music-<area> with their content keys unchanged (key = lowercased path under
	// Audio/...), small areas stay in Resources, the starters are embedded, and the manifest a build ships agrees.
	private static void MusicPacksOnline()
	{
		// pack area -> folder (under Game/Audio/Resources/Audio) it came from, and where its files live now
		string[][] packs =
		{
			new[] { null, "Igloo/Music", "Igloo" }, // spread over several packs, like the next; MusicPackRules says what may need what
			new[] { null, "TemporaryContent", "Events" },
			new[] { "music-mtblizzard", "MtBlizzard", "MtBlizzard" },
			new[] { "music-diving", "Diving", "Diving" },
			new[] { "music-sunset", "SunSet", "SunSet" },
			new[] { "music-town", "Town", "Town" },
			new[] { "music-beach", "Beach", "Beach" },
			new[] { "music-boardwalk", "Boardwalk", "Boardwalk" }
		};
		AddressableAssetSettings s = AddressableAssetSettingsDefaultObject.GetSettings(true);
		System.Reflection.MethodInfo entryLines = typeof(GenerateManifest).GetMethod("EntryLines", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public, null, new[] { typeof(AddressableAssetEntry), typeof(string) }, null);
		// The game reads the manifest into dictionaries at startup, so a key listed twice stops it at the logo.
		string[] twice = File.ReadLines(Path.Combine(Application.dataPath, "Generated/Resources/Configuration/embedded_content_manifest.txt")).Where(line => line.StartsWith("asset:", StringComparison.Ordinal) || line.StartsWith("bundle:", StringComparison.Ordinal)).GroupBy(line => line.Split('?')[0]).Where(group => group.Count() > 1).Select(group => group.Key).ToArray();
		Check(twice.Length == 0, "the committed manifest lists every key once (twice: " + string.Join(", ", twice.Take(5)) + ")");
		string[] manifest = File.ReadAllLines(Path.Combine(Application.dataPath, "Generated/Resources/Configuration/embedded_content_manifest.txt")).Where(line => line.StartsWith("asset:audio/", StringComparison.Ordinal)).ToArray();
		foreach (string[] pack in packs)
		{
			string oldFolder = "Assets/Game/Audio/Resources/Audio/" + pack[1];
			string newRoot = "Assets/Game/Audio/Online/" + pack[2] + "/AssetBundles/Audio/" + pack[1];
			Check(!AssetDatabase.IsValidFolder(oldFolder), "pack folder left Resources: " + pack[1]);
			Check(AssetDatabase.IsValidFolder(newRoot), "pack folder exists under Online: " + pack[1]);
			int wrong = 0;
			List<string> notInManifest = new List<string>();
			List<AddressableAssetEntry> entries = AssetDatabase.FindAssets("", new[] { newRoot }).Distinct().Where(guid => !AssetDatabase.IsValidFolder(AssetDatabase.GUIDToAssetPath(guid))).Select(guid => s.FindAssetEntry(guid)).ToList();
			Check(entries.Count > 0 && entries.All(e => e != null && (pack[0] == null ? ContentProfiles.IsOnlineGroup(e.parentGroup) : e.parentGroup.Name == "online-" + pack[0])), "everything in the folder is in its pack: " + pack[1]);
			foreach (AddressableAssetEntry entry in entries.Where(e => e != null))
			{
				string rel = entry.AssetPath.Substring(("Assets/Game/Audio/Online/" + pack[2] + "/AssetBundles/").Length);
				int dot = rel.LastIndexOf('.');
				string expected = "asset:" + (dot > 0 ? rel.Substring(0, dot) : rel).ToLowerInvariant() + "?";
				string line = ((List<string>)entryLines.Invoke(null, new object[] { entry, "standalonelinux64" }))[0];
				if (!line.StartsWith(expected, StringComparison.Ordinal) || !entry.labels.Contains("pack:" + entry.parentGroup.Name.Substring("online-".Length))) wrong++;
				if (!manifest.Any(m => m.StartsWith(expected + "dl=bundle:", StringComparison.Ordinal))) notInManifest.Add(expected);
			}
			Check(notInManifest.Count == 0, "the committed manifest loads " + pack[1] + " from its pack (missing: " + string.Join(", ", notInManifest) + ")");
			Check(wrong == 0, "every entry of " + pack[1] + " keeps its Resources key and label (wrong: " + wrong + ")");
		}
		foreach (string kept in new[] { "Default", "Settings", "DotsShop", "Games", "HerbertBase", "BoxDimension", "ClothingDesigner", "Starter", "Igloo/Ambience" })
		{
			Check(AssetDatabase.IsValidFolder("Assets/Game/Audio/Resources/Audio/" + kept), "core audio stays in Resources: " + kept);
		}
		Check(File.Exists(Path.Combine(Application.dataPath, "Game/Audio/Resources/Audio/Igloo/Audio.Igloo.prefab")), "the igloo base prefab stays embedded");
		MusicPackRules(s);
	}

	// Web builds leave out model data that no material needs. Only there, and never the bones of a model that penguins wear.
	private static void WebMeshData()
	{
		Func<bool> on = () => PlayerSettings.stripUnusedMeshComponents;
		bool before = on();
		Check(!before, "the project setting leaves models as they are");
		using (WebGLMeshData.LeaveOutUnused(BuildTarget.WebGL)) Check(on(), "a web build leaves out unused model data");
		using (WebGLMeshData.LeaveOutUnused(BuildTarget.StandaloneWindows64)) Check(on() == before, "a desktop build keeps it");
		using (WebGLMeshData.LeaveOutUnused(BuildTarget.Android)) Check(on() == before, "an Android build keeps it");
		Check(on() == before, "the setting is back after a web build");
		string[] missing = WebGLMeshData.MissingInWorn();
		Check(missing.Length == 0, "clothing models on show in a room are in " + WebGLMeshData.Worn + " too (missing: " + string.Join(", ", missing) + ")");
		SkinnedMeshRenderer[] worn = AssetDatabase.LoadAssetAtPath<GameObject>(WebGLMeshData.Worn).GetComponentsInChildren<SkinnedMeshRenderer>(true);
		Check(worn.Length > 0 && worn.All(r => r.sharedMesh != null && r.sharedMaterials.Length == 2 && r.sharedMaterials.All(m => m != null && m.shader != null)), "every worn model has its model and both materials");
	}

	// Gzip is the default for web builds: Brotli is only used by a build that asks for it, and never stays in the project.
	private static void WebCompressionChoice()
	{
		Func<WebGLCompressionFormat> format = () => PlayerSettings.WebGL.compressionFormat;
		Check(format() == WebGLCompressionFormat.Gzip && PlayerSettings.WebGL.decompressionFallback, "web builds use gzip unless asked otherwise");
		using (WebGLCompression.For(BuildTarget.WebGL, false)) Check(format() == WebGLCompressionFormat.Gzip, "a normal web build uses gzip");
		using (WebGLCompression.For(BuildTarget.StandaloneWindows64, true)) Check(format() == WebGLCompressionFormat.Gzip, "the choice is for web builds only");
		using (WebGLCompression.For(BuildTarget.WebGL, true)) Check(format() == WebGLCompressionFormat.Brotli && PlayerSettings.WebGL.decompressionFallback, "a Brotli build uses Brotli, and still starts on a server without the setting");
		Check(format() == WebGLCompressionFormat.Gzip && PlayerSettings.WebGL.decompressionFallback, "gzip is back after a Brotli build");
		string page = File.ReadAllText(Path.Combine(Application.dataPath, "WebGLTemplates/Disney WebGL Template/index.html"));
		Check(PlayerSettings.WebGL.nameFilesAsHashes && page.Contains("cacheControl: keptFiles.control") && page.Contains("keptFiles.prepare(config"), "browsers keep the game files: hashed names, and the page says so");
	}

	// WebGL2 has no compute, and target 4.5 or higher asks for it: Unity leaves such a shader out of a web build without a warning,
	// and what uses it is drawn pink. 4.0 only adds geometry shaders, which Unity doesn't ask for when the shader has none.
	private static readonly Regex targetAboveWeb = new Regex(@"^\s*#pragma\s+target\s+(4\.[5-9]|[5-9])", RegexOptions.Multiline);

	private static void ShadersDrawOnWeb()
	{
		Check(targetAboveWeb.IsMatch("  #pragma target 4.5") && !targetAboveWeb.IsMatch("#pragma target 4.0\n#pragma target 3.5"), "the check knows which shader targets are too high for the web");
		string[] tooHigh = AssetDatabase.FindAssets("t:Shader", new[] { "Assets" })
			.Select(AssetDatabase.GUIDToAssetPath)
			.Where(path => path.EndsWith(".shader") && targetAboveWeb.IsMatch(File.ReadAllText(path)))
			.ToArray();
		Check(tooHigh.Length == 0, "every shader can be drawn on the web (target below 4.5) " + string.Join(", ", tooHigh));
	}

	// The largest music pack, in MB of compressed audio: browsers don't keep very big files, so those would download on every visit.
	private const float MaxMusicPackMb = 35f;

	private static readonly string[] partyFamilies = { "halloween", "holiday", "medieval", "pirate", "summersplash", "color", "worldpenguinday" };

	// The party a pack belongs to, or null for a pack that isn't one party's own.
	private static string PartyFamily(string area)
	{
		if (area == "music-halloween-songs") return null; // also igloo songs
		return partyFamilies.FirstOrDefault(family => area.Replace("summerbeach", "summersplash").Contains(family));
	}

	// Loading anything from a pack downloads every pack it references, whole. So: a pack may only need music that is shared or its
	// own party's, no music pack is too big to be cached, and the party catalog lists the party music its event packs need.
	private static void MusicPackRules(AddressableAssetSettings s)
	{
		Check(PartyFamily("music-holiday-town") == "holiday" && PartyFamily("event-summerbeach2018") == "summersplash" && PartyFamily("music-town-shared") == null && PartyFamily("music-halloween-songs") == null, "packs are matched to their party");
		Dictionary<string, string> areaOf = new Dictionary<string, string>();
		foreach (AddressableAssetGroup group in s.groups.Where(ContentProfiles.IsOnlineGroup))
		{
			foreach (AddressableAssetEntry entry in group.entries.Where(e => !string.IsNullOrEmpty(e.AssetPath))) areaOf[entry.AssetPath] = group.Name.Substring("online-".Length);
		}
		Dictionary<string, string[]> direct = new Dictionary<string, string[]>();
		Dictionary<string, HashSet<string>> needs = new Dictionary<string, HashSet<string>>();
		Dictionary<string, HashSet<string>> holds = new Dictionary<string, HashSet<string>>();
		foreach (KeyValuePair<string, string> root in areaOf)
		{
			if (!needs.ContainsKey(root.Value))
			{
				needs[root.Value] = new HashSet<string>();
				holds[root.Value] = new HashSet<string>();
			}
			Queue<string> queue = new Queue<string>(new[] { root.Key });
			while (queue.Count > 0)
			{
				string path = queue.Dequeue();
				if (!holds[root.Value].Add(path)) continue;
				string[] references;
				if (!direct.TryGetValue(path, out references)) direct[path] = references = AssetDatabase.GetDependencies(path, false);
				foreach (string reference in references)
				{
					string area;
					if (!areaOf.TryGetValue(reference, out area)) queue.Enqueue(reference);
					else if (area != root.Value) needs[root.Value].Add(area);
				}
			}
		}

		System.Reflection.PropertyInfo size = typeof(AudioImporter).GetProperty("compSize", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
		Check(size != null, "the compressed size of a sound can be read");
		foreach (string area in needs.Keys.OrderBy(a => a, StringComparer.Ordinal))
		{
			string[] foreign = needs[area].Where(other => other.StartsWith("music-", StringComparison.Ordinal) && PartyFamily(other) != null && PartyFamily(other) != PartyFamily(area)).ToArray();
			Check(foreign.Length == 0, "pack:" + area + " needs no other party's music (" + string.Join(", ", foreign) + ")");
			if (area.StartsWith("music-igloo-", StringComparison.Ordinal)) Check(needs[area].Count == 0, "pack:" + area + " needs no other pack: one igloo song is one download (" + string.Join(", ", needs[area]) + ")");
			if (!area.StartsWith("music-", StringComparison.Ordinal) || size == null) continue;
			float mb = holds[area].Select(path => AssetImporter.GetAtPath(path)).OfType<AudioImporter>().Sum(importer => Convert.ToSingle(size.GetValue(importer, null))) / 1000000f;
			Debug.Log("MUSIC PACK " + area + " " + mb.ToString("0.0") + " MB, needs: " + string.Join(", ", needs[area].OrderBy(a => a, StringComparer.Ordinal)));
			Check(mb <= MaxMusicPackMb, "pack:" + area + " is small enough for a browser to keep: " + mb.ToString("0.0") + " MB");
		}
		foreach (string area in new[] { "event-holiday", "event-frozenpartytakeover" })
		{
			Check(needs.ContainsKey(area) && !needs[area].Contains("event-halloween"), "pack:" + area + " doesn't download the Halloween pack");
		}
		// The room music each date switches to, as set on the annual events controller in the Boot scene.
		Dictionary<int, HashSet<string>> roomMusic = new Dictionary<int, HashSet<string>>();
		int eventId = -1;
		foreach (string line in File.ReadLines(Path.Combine(Application.dataPath, "Game/Core/Scenes/Boot.unity")).Select(l => l.Trim()))
		{
			if (line.StartsWith("- eventID: ", StringComparison.Ordinal)) eventId = int.Parse(line.Substring("- eventID: ".Length));
			if (!line.StartsWith("EventAudioKey: ", StringComparison.Ordinal)) continue;
			string suffix = "/" + line.Substring("EventAudioKey: ".Length) + ".prefab";
			string area = areaOf.Where(pair => pair.Key.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)).Select(pair => pair.Value).FirstOrDefault();
			Check(area != null, "party room music is in a pack: " + suffix);
			if (area == null) continue;
			if (!roomMusic.ContainsKey(eventId)) roomMusic[eventId] = new HashSet<string>();
			roomMusic[eventId].Add(area);
		}
		Check(roomMusic.Count > 0, "party room music was found in the Boot scene (" + roomMusic.Count + " dates)");
		foreach (PartyEntry party in PartyCatalog.Load().parties)
		{
			string[] rooms = new[] { party.id }.Concat(party.phases.Select(phase => phase.id)).Where(roomMusic.ContainsKey).SelectMany(id => roomMusic[id]).Distinct().Where(area => !party.packs.Contains("pack:" + area)).ToArray();
			Check(rooms.Length == 0, "party " + party.id + " " + party.name + " lists the room music it switches to (" + string.Join(", ", rooms) + ")");
			IEnumerable<string> music = party.packs.Select(label => label.Substring("pack:".Length)).Where(needs.ContainsKey).SelectMany(area => needs[area]).Where(area => area.StartsWith("music-", StringComparison.Ordinal) && PartyFamily(area) != null || area == "music-party-shared");
			string[] unlisted = music.Distinct().Where(area => !party.packs.Contains("pack:" + area)).ToArray();
			Check(unlisted.Length == 0, "party " + party.id + " " + party.name + " lists the music its packs need (" + string.Join(", ", unlisted) + ")");
		}
	}

	// Scenes in Build Settings load as before; others come from Addressables by address. A scene name that matches two
	// different scenes must not silently pick one.
	private static void SceneRouting()
	{
		Check(ContentSceneLoader.RouteFor(true, null) == SceneRoute.Build, "in Build Settings, no address: Build");
		Check(ContentSceneLoader.RouteFor(true, "assets/x.unity") == SceneRoute.Build, "in Build Settings wins over an address");
		Check(ContentSceneLoader.RouteFor(false, "assets/x.unity") == SceneRoute.Addressables, "not in the build, with an address: Addressables");
		Check(ContentSceneLoader.RouteFor(false, null) == SceneRoute.Missing, "not in the build, no address: Missing");

		string[] keys = { "assets/a/pirateparty2018.unity", "assets/a/other.unity", "assets/a/pirateparty2018.prefab", "7f3e0c1d2b4a" };
		Check(ContentSceneLoader.PickAddress("PirateParty2018", keys) == "assets/a/pirateparty2018.unity", "the scene key is found by file name");
		Check(ContentSceneLoader.PickAddress("pirateparty2018", keys) == "assets/a/pirateparty2018.unity", "the name match ignores case");
		Check(ContentSceneLoader.PickAddress("Nope", keys) == null, "no matching scene: null");
		Check(ContentSceneLoader.PickAddress("Assets/A/PirateParty2018.unity", keys) == "assets/a/pirateparty2018.unity", "a scene named by project path is found");
		Check(ContentSceneLoader.PickAddress("Assets/A/Resources/PirateParty2018.unity", keys) == "assets/a/pirateparty2018.unity", "a scene named by the path it had before its folder was renamed is found");
		Check(ContentSceneLoader.PickAddress("Dup", new[] { "assets/a/dup.unity", "assets/b/dup.unity" }) == null, "two scenes with one file name: null, not a guess");
		Check(ContentSceneLoader.PickAddress("Dup", new[] { "assets/a/dup.unity", "Assets/A/Dup.unity" }) == "assets/a/dup.unity", "the same key listed by two catalogs is one scene");
		Check(ContentSceneLoader.PickAddress("x", new string[0]) == null && ContentSceneLoader.PickAddress("", keys) == null && ContentSceneLoader.PickAddress(null, keys) == null, "empty inputs: null");

		ContentSceneOperation failing = ContentSceneOperation.Failing("boom");
		Check(failing.IsDone && failing.Failed && failing.Error == "boom" && failing.Progress == 0f, "a failing operation is done, failed, with its error");
		Check(!failing.keepWaiting, "a failing operation doesn't make a coroutine wait");
	}

	// The scene call sites go through ContentSceneLoader, so a scene that isn't in Build Settings can still be loaded.
	// (PlayMaker actions, benchmarks and test runners keep SceneManager: they only ever touch in-build scenes.)
	private static readonly string[] sceneCallSites =
	{
		"Game/Scripts/ClubPenguin/SceneTransitionService.cs",
		"Game/Scripts/ClubPenguin/SpecialEvents/AbstractEventCutsceneController.cs",
		"Game/Scripts/ClubPenguin/SpecialEvents/ScheduledAdjustments.cs",
		"ClassicMiniGames/Scripts/ClassicMiniGames/MinigameFramework/MinigameManager.cs",
		"ClassicMiniGames/Scripts/ClassicMiniGames/LoadLevelOnClick.cs",
		"ClassicMiniGames/Scripts/ClassicMiniGames/SmoothieSmash/mg_ss_GameController.cs",
		"ClassicMiniGames/Scripts/ClassicMiniGames/PuffleRoundup/mg_pr_GameController.cs",
		"ClassicMiniGames/Scripts/ClassicMiniGames/Pizzatron/mg_pt_GameController.cs",
		"ClassicMiniGames/Scripts/ClassicMiniGames/JetpackReboot/mg_jr_GameController.cs",
		"ClassicMiniGames/Scripts/ClassicMiniGames/IceFishing/mg_if_GameController.cs",
		"ClassicMiniGames/Scripts/ClassicMiniGames/BeanCounter/mg_bc_GameController.cs",
	};

	private static void CallSitesUseLoader()
	{
		Regex banned = new Regex("SceneManager\\s*\\.\\s*(LoadScene|LoadSceneAsync|UnloadSceneAsync)\\s*\\(");
		foreach (string relative in sceneCallSites)
		{
			string path = Path.Combine(Application.dataPath, relative);
			string text = File.Exists(path) ? File.ReadAllText(path) : "";
			Check(text.Length > 0, "call site exists: " + relative);
			Check(!banned.IsMatch(text), "no direct SceneManager load or unload left: " + relative);
			Check(text.Contains("ContentSceneLoader."), "uses ContentSceneLoader: " + relative);
		}
	}

	private sealed class FakeDownload : IContentDownload
	{
		public bool IsDone { get; set; }
		public bool Failed { get; set; }
		public float Progress { get; set; }
		public long TotalBytes { get; set; }
	}

	// iceberg.json is operator-edited and fetched over the network: whatever it holds, the launch continues.
	private static void RequiredPacks()
	{
		Check(IcebergRequiredPacks.Parse("{\"required\":[\"pack:a\",\"pack:b-2\"]}").SequenceEqual(new[] { "pack:a", "pack:b-2" }), "required packs are read in order");
		Check(IcebergRequiredPacks.Parse("{\"required\":[\"pack:a\",\"pack:a\"]}").Length == 1, "a pack named twice is one pack");
		foreach (string bad in new[] { "", null, "{", "{}", "[]", "not json", "{\"required\":\"pack:a\"}", "{\"required\":[1,null,\"x\",\"../pack:a\"]}", "{\"required\":[\"pack:A\",\"pack:\",\"pack:a/b\"]}", "{\"required\":{\"0\":\"pack:a\"}}" })
		{
			string[] result = null;
			bool threw = Throws(() => result = IcebergRequiredPacks.Parse(bad));
			Check(!threw && result != null && result.Length == 0, "no required packs from: " + (bad == null ? "null" : bad.Length == 0 ? "(empty)" : bad));
		}
		StringBuilder big = new StringBuilder("{\"required\":[");
		for (int i = 0; i < 100000; i++) big.Append(i == 0 ? "" : ",").Append("\"pack:a").Append(i % 7).Append("\"");
		big.Append("]}");
		string[] bigResult = null;
		Check(!Throws(() => bigResult = IcebergRequiredPacks.Parse(big.ToString())) && bigResult != null && bigResult.Length <= 200, "a 100 000-entry list doesn't throw and stays small");
	}

	// Required-pack download: on failure the player chooses; nothing restarts or gives up by itself.
	private static void UpdateFlow()
	{
		int starts = 0;
		FakeDownload current = null;
		Func<IContentDownload> start = () => { starts++; current = new FakeDownload(); return current; };
		ContentUpdateFlow flow = new ContentUpdateFlow(start);
		Check(flow.Current == ContentUpdateFlow.State.Idle && starts == 0, "a new flow is idle and has started nothing");
		flow.Retry(); flow.Continue(); flow.Tick();
		Check(flow.Current == ContentUpdateFlow.State.Idle && starts == 0, "Retry, Continue and Tick do nothing before Begin");
		flow.Begin();
		flow.Begin();
		Check(flow.Current == ContentUpdateFlow.State.Downloading && starts == 1, "Begin starts one download, once");
		flow.Tick();
		Check(flow.Current == ContentUpdateFlow.State.Downloading, "still downloading while the download isn't done");
		current.IsDone = true; current.Failed = true;
		flow.Tick();
		Check(flow.Current == ContentUpdateFlow.State.AwaitingChoice, "a failed download waits for the player");
		flow.Tick(); flow.Tick();
		Check(starts == 1 && flow.Current == ContentUpdateFlow.State.AwaitingChoice, "nothing restarts by itself");
		flow.Retry();
		Check(starts == 2 && flow.Current == ContentUpdateFlow.State.Downloading, "Retry starts a new download");
		current.IsDone = true;
		flow.Tick();
		Check(flow.Current == ContentUpdateFlow.State.Done && !flow.Continued, "a successful download finishes the flow");
		flow.Retry(); flow.Continue();
		Check(starts == 2 && flow.Current == ContentUpdateFlow.State.Done && !flow.Continued, "Retry and Continue after Done do nothing");

		ContentUpdateFlow second = new ContentUpdateFlow(start);
		second.Begin();
		current.IsDone = true; current.Failed = true;
		second.Tick();
		second.Continue();
		Check(second.Current == ContentUpdateFlow.State.Done && second.Continued, "Continue after a failure plays on with what is cached");
	}

	// The launch step is a component on the boot scene's content-system object.
	private static void BootCarriesLaunchStep()
	{
		string guid = AssetDatabase.AssetPathToGUID("Assets/Game/Scripts/ClubPenguin/InitContentPacksAction.cs");
		string boot = File.ReadAllText(Path.Combine(Application.dataPath, "Game/Core/Scenes/Boot.unity"));
		Check(!string.IsNullOrEmpty(guid) && boot.Contains(guid), "Boot.unity carries InitContentPacksAction");
	}

	// Rooms outside the main download: each is alone in its pack, and every way there downloads it before the player leaves.
	private static readonly string[] packedRooms = { "MtBlizzardSummit" };

	private static void RoomPacksOnline()
	{
		AddressableAssetSettings s = AddressableAssetSettingsDefaultObject.GetSettings(true);
		HashSet<string> zones = new HashSet<string>(AssetDatabase.FindAssets("t:ZoneDefinition").Select(guid => AssetDatabase.LoadAssetAtPath<ZoneDefinition>(AssetDatabase.GUIDToAssetPath(guid))).Where(zone => zone != null).Select(zone => zone.SceneName));
		foreach (string room in packedRooms)
		{
			string path = "Assets/Game/World/Scenes/" + room + ".unity";
			string area = "room-" + room.ToLowerInvariant();
			Check(zones.Contains(room), room + " is a room");
			Check(!EditorBuildSettings.scenes.Any(scene => scene.path == path), room + " is not in Build Settings");
			AddressableAssetEntry entry = s.FindAssetEntry(AssetDatabase.AssetPathToGUID(path));
			Check(entry != null && entry.parentGroup.Name == "online-" + area && entry.labels.Contains("pack:" + area) && entry.parentGroup.entries.Count == 1, room + " is alone in pack:" + area);
			Check(entry != null && ContentSceneLoader.PickAddress(room, s.groups.Where(group => group != null).SelectMany(group => group.entries).Select(e => e.address)) == entry.address, room + " is found by its name");
		}
		string travel = File.ReadAllText(Path.Combine(Application.dataPath, "Game/Scripts/ClubPenguin/ZoneTransitionService.cs"));
		Check(Regex.Matches(travel, "public void LoadZone\\(string ").Count == Regex.Matches(travel, "DownloadRoomFirst\\(").Count, "travel downloads a room first on every platform");
	}

	// A scene whose content can't be downloaded fails fast and the transition falls back; it never waits on it.
	private static void FailingOperation()
	{
		ContentSceneOperation failing = ContentSceneOperation.Failing("x");
		Check(failing.IsDone && failing.Failed && failing.Error == "x" && failing.Progress == 0f && !failing.IsDownloading, "a failed scene operation is done, failed, not downloading, at 0 progress");
		failing.AllowSceneActivation = true;
		Check(failing.IsDone && failing.Failed, "allowing activation on a failed operation changes nothing");

		string transition = File.ReadAllText(Path.Combine(Application.dataPath, "Game/Scripts/ClubPenguin/SceneTransitionService.cs"));
		Check(transition.Contains("Operation.Failed"), "SceneTransitionService reads Failed on its queued scene operations");
		Check(transition.Contains("ContentProgress") && transition.Contains("IsDownloadingContent"), "SceneTransitionService exposes the content download progress");
		Check(transition.Contains("ContentNoticePopup.Show(ContentNoticePopup.DownloadFailedText)"), "SceneTransitionService shows the could-not-download popup");
		Check(ContentNoticePopup.DownloadFailedText == "Couldn't download content", "the popup says Couldn't download content");
	}

	// Online builds get two settings actions: download everything (with its size) and clear what was downloaded.
	private static void SettingsRows()
	{
		Check(SettingsContentPanel.DownloadLabel(1) == "Download all content (1 MB)", "under a megabyte rounds up to 1 MB");
		Check(SettingsContentPanel.DownloadLabel(5242880L) == "Download all content (5 MB)" && SettingsContentPanel.DownloadLabel(5242881L) == "Download all content (6 MB)", "the size is in whole megabytes, rounded up");
		Check(SettingsContentPanel.DownloadLabel(0) == null && SettingsContentPanel.DownloadLabel(-5) == null, "nothing to download: no label");
		string panel = File.ReadAllText(Path.Combine(Application.dataPath, "Game/Scripts/ClubPenguin/UI/SettingsContentPanel.cs"));
		Check(panel.Contains("Download all content (") && panel.Contains("Clear downloaded content"), "the panel has both actions' literal text");
		string controller = File.ReadAllText(Path.Combine(Application.dataPath, "Game/Scripts/ClubPenguin/UI/SettingsController.cs"));
		Check(controller.Contains("SettingsContentPanel") && controller.Contains("ClientInfo.IsOnlineBuild"), "the settings screen adds the panel in Online builds only");
	}

	// packs.json is what the server validates on a base upload: the content version and the packs with their sizes.
	private static void PacksJsonFormat()
	{
		const string version = "b8d27e191abcbd47534075111f6cb5dcd9aa56f7";
		Check(PacksJson.Build(version, new[] { ("pack:homescreen", 5L) }) == "{\"contentVersion\":\"" + version + "\",\"packs\":[{\"label\":\"pack:homescreen\",\"bytes\":5}]}", "packs.json for one pack, exactly");
		Check(PacksJson.Build(version, new (string, long)[0]) == "{\"contentVersion\":\"" + version + "\",\"packs\":[]}", "packs.json with no packs");
		Check(PacksJson.Build(version, new[] { ("pack:a", 1L), ("pack:b-2", 0L) }).Contains("},{\"label\":\"pack:b-2\",\"bytes\":0}"), "several packs, in order, zero bytes allowed");
		Check(Throws(() => PacksJson.Build(version, new[] { ("homescreen", 5L) })), "a label without the pack: prefix is refused");
		Check(Throws(() => PacksJson.Build(version, new[] { ("pack:Bad", 5L) })) && Throws(() => PacksJson.Build(version, new[] { ("pack:a\"b", 5L) })), "a bad label is refused");
		Check(Throws(() => PacksJson.Build(version, new[] { ("pack:a", -1L) })), "a negative size is refused");
		foreach (string bad in new[] { "", null, "B8D27E191ABCBD47534075111F6CB5DCD9AA56F7", "b8d27e19", version + "0", "g8d27e191abcbd47534075111f6cb5dcd9aa56f7" })
		{
			Check(Throws(() => PacksJson.Build(bad, new[] { ("pack:a", 1L) })), "contentVersion is refused unless 40 lowercase hex: " + (bad ?? "null"));
		}
	}

	// Pack sizes are the built bundle files of each online group.
	private static void PacksMeasure()
	{
		AddressableAssetSettings s = AddressableAssetSettingsDefaultObject.GetSettings(true);
		ContentProfiles.Ensure(s);
		string dir = Path.Combine(Path.GetTempPath(), "iceberg-packs-" + Guid.NewGuid().ToString("N"));
		AddressableAssetGroup a = null, b = null, empty = null;
		try
		{
			Directory.CreateDirectory(dir);
			File.WriteAllBytes(Path.Combine(dir, "online-selftest_assets_all_abc123.bundle"), new byte[100]);
			File.WriteAllBytes(Path.Combine(dir, "online-selftest_scenes_all_def456.bundle"), new byte[50]);
			File.WriteAllBytes(Path.Combine(dir, "online-selftestother_assets_all_x.bundle"), new byte[9]);
			File.WriteAllBytes(Path.Combine(dir, "online-other_assets_all_x.bundle"), new byte[3]);
			File.WriteAllBytes(Path.Combine(dir, "core_assets_all.bundle"), new byte[7]);
			File.WriteAllBytes(Path.Combine(dir, "catalog_1.17.2.1.bin"), new byte[11]);
			a = ContentProfiles.EnsureGroup(s, "selftest");
			b = ContentProfiles.EnsureGroup(s, "other");
			empty = ContentProfiles.EnsureGroup(s, "nothing-built");
			var packs = PacksJson.Measure(dir, s);
			Check(packs.Contains(("pack:selftest", 150L)), "a pack is the sum of its group's bundle files (and not a group whose name merely starts the same)");
			Check(packs.Contains(("pack:other", 3L)), "another pack, its own bundle only");
			Check(!packs.Any(p => p.label == "pack:nothing-built"), "a group with no built bundle is not a pack");
			Check(packs.Select(p => p.label).SequenceEqual(packs.Select(p => p.label).OrderBy(l => l, StringComparer.Ordinal)), "packs come in label order");
		}
		finally
		{
			foreach (AddressableAssetGroup group in new[] { a, b, empty }) if (group != null) s.RemoveGroup(group);
			if (Directory.Exists(dir)) Directory.Delete(dir, true);
		}
	}

	// A player downloads the title screen with its default background, plus one party's background, in one orientation.
	private static void TitleScreenPacks()
	{
		const string root = "Assets/Game/UI/HomeScreen/AssetBundles/";
		AddressableAssetSettings s = AddressableAssetSettingsDefaultObject.GetSettings(true);
		Dictionary<string, string> packOf = s.groups.Where(ContentProfiles.IsOnlineGroup).SelectMany(group => group.entries).Where(entry => !string.IsNullOrEmpty(entry.AssetPath)).ToDictionary(entry => entry.AssetPath, entry => entry.parentGroup.Name.Substring("online-".Length));
		string[] manifest = File.ReadAllLines(Path.Combine(Application.dataPath, "Generated/Resources/Configuration/embedded_content_manifest.txt"));
		foreach (string orientation in new[] { "Landscape", "Portrait" })
		{
			string titlePack = "homescreen-" + orientation.ToLowerInvariant();
			string folder = root + "Resources_" + orientation + "/Prefabs";
			string title = File.ReadAllText(folder + "/HomeScreen.prefab");
			Match standard = Regex.Match(title, "DefaultHomeScreen:\\s+Key: Prefabs/(\\S+)");
			Check(standard.Success, orientation + " title screen names a default background");
			foreach (string path in AssetDatabase.FindAssets("t:Prefab", new[] { folder }).Select(AssetDatabase.GUIDToAssetPath))
			{
				string name = Path.GetFileNameWithoutExtension(path);
				string expected = name == "HomeScreen" || name == standard.Groups[1].Value ? titlePack : "homescreen-" + name.Substring("Homescreen_BG_".Length).ToLowerInvariant() + "-" + orientation.ToLowerInvariant();
				string pack;
				packOf.TryGetValue(path, out pack);
				Check(pack == expected, orientation + " " + name + " is in pack:" + expected + " (" + pack + ")");
				Check(pack == null || s.groups.First(group => group != null && group.Name == "online-" + pack).entries.Count == (pack == titlePack ? 2 : 1), "pack:" + pack + " holds nothing else");
				string[] other = AssetDatabase.GetDependencies(path, true).Where(packOf.ContainsKey).Select(used => packOf[used]).Where(used => used != pack && used != "homescreen").Distinct().ToArray();
				Check(other.Length == 0, orientation + " " + name + " needs no other pack (" + string.Join(", ", other) + ")");
				if (orientation == "Portrait") Check(manifest.Any(line => line.StartsWith("asset:prefabs/" + name.ToLowerInvariant() + "?", StringComparison.Ordinal) && line.Contains("/online-" + pack + "&")), "the committed manifest loads " + name + " from pack:" + pack);
			}
		}
	}

	// The committed manifest is written for one platform. A build for any other must get its own title screen from it.
	private static void ManifestOrientationPerPlatform()
	{
		AddressableAssetSettings s = AddressableAssetSettingsDefaultObject.GetSettings(true);
		string[] committed = File.ReadAllLines(Path.Combine(Application.dataPath, "Generated/Resources/Configuration/embedded_content_manifest.txt"));
		string from = committed.Any(line => line.Contains("/generated/android/")) ? "/generated/android/" : null;
		Check(from != null, "the committed manifest is the Android one");
		if (from == null) return;
		foreach (string platform in new[] { "webgl", "standalonewindows64", "standalonelinux64", "standaloneosx", "android", "ios" })
		{
			string orientation = platform == "android" || platform == "ios" ? "portrait" : "landscape";
			string[] renamed = committed.Select(line => line.Replace(from, "/generated/" + platform + "/")).ToArray();
			List<string> built = ManifestOrientation.ForPlatform(renamed, s, platform);
			List<string> problems = ManifestOrientation.Problems(built, s, platform);
			Check(problems.Count == 0, platform + " gets the " + orientation + " title screen (" + string.Join("; ", problems.Take(3)) + ")");
			Check(built.Any(line => line.StartsWith("asset:prefabs/homescreen?", StringComparison.Ordinal) && line.Contains("/online-homescreen-" + orientation + "&")), platform + " loads the title screen from pack:homescreen-" + orientation);
			Check(built.Select(line => line.Split('?')[0]).Where(key => key.StartsWith("asset:", StringComparison.Ordinal) || key.StartsWith("bundle:", StringComparison.Ordinal)).GroupBy(key => key).All(same => same.Count() == 1), platform + " has no manifest key twice");
			Check(built.Count == renamed.Length && built.Where(line => !line.Contains("homescreen")).SequenceEqual(renamed.Where(line => !line.Contains("homescreen"))), platform + " keeps every other manifest line");
			if (platform == "webgl")
			{
				List<string> phone = ManifestOrientation.WebPhoneProblems(built, s);
				Check(phone.Count == 0, "a phone gets the portrait title screen from the web manifest (" + string.Join("; ", phone.Take(3)) + ")");
				Check(built.Select(Disney.Kelowna.Common.WebPhone.PortraitManifestLine).Where((line, i) => line != built[i]).All(line => line.Contains("homescreen")), "a phone keeps every other web manifest line");
			}
			if (orientation == "landscape") Check(ManifestOrientation.Problems(renamed, s, platform).Count > 0, platform + " with only the platform's name changed is noticed");
		}

		// Assets in Resources are found through their folder when the game runs, so one manifest line serves both versions, as
		// long as both exist with the same file type.
		string[] paths = AssetDatabase.GetAllAssetPaths().Where(path => !AssetDatabase.IsValidFolder(path)).ToArray();
		HashSet<string> all = new HashSet<string>(paths);
		string[] single = paths.Where(path => path.Contains("/Resources_Landscape/") && !all.Contains(path.Replace("/Resources_Landscape/", "/Resources_Portrait/")) || path.Contains("/Resources_Portrait/") && !all.Contains(path.Replace("/Resources_Portrait/", "/Resources_Landscape/"))).ToArray();
		Check(single.Length == 0, "every landscape or portrait asset has its other version (" + string.Join(", ", single) + ")");
	}

	// Assets in a Resources_Landscape / Resources_Portrait folder are keyed relative to that folder, and only the platform's
	// orientation is in its manifest: an online asset keeps both rules after its Resources folder became AssetBundles.
	private static void ManifestOrientationKeys()
	{
		AddressableAssetSettings s = AddressableAssetSettingsDefaultObject.GetSettings(true);
		ContentProfiles.Ensure(s);
		AddressableAssetGroup online = null;
		try
		{
			Directory.CreateDirectory("Assets/IcebergTest/AssetBundles/Resources_Landscape/Prefabs");
			Directory.CreateDirectory("Assets/IcebergTest/AssetBundles/Resources_Portrait/Prefabs");
			Directory.CreateDirectory("Assets/IcebergTest/AssetBundles/Plain");
			File.WriteAllText("Assets/IcebergTest/AssetBundles/Resources_Landscape/Prefabs/p.txt", "p");
			File.WriteAllText("Assets/IcebergTest/AssetBundles/Resources_Portrait/Prefabs/q.txt", "q");
			File.WriteAllText("Assets/IcebergTest/AssetBundles/Plain/r.txt", "r");
			AssetDatabase.Refresh();
			online = ContentProfiles.EnsureGroup(s, "selftest");
			AddressableAssetEntry landscape = s.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID("Assets/IcebergTest/AssetBundles/Resources_Landscape/Prefabs/p.txt"), online, false, false);
			AddressableAssetEntry portrait = s.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID("Assets/IcebergTest/AssetBundles/Resources_Portrait/Prefabs/q.txt"), online, false, false);
			AddressableAssetEntry plain = s.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID("Assets/IcebergTest/AssetBundles/Plain/r.txt"), online, false, false);

			List<string> landscapeOnLinux = GenerateManifest.EntryLines(landscape, "standalonelinux64");
			Check(landscapeOnLinux.Count == 1 && landscapeOnLinux[0].StartsWith("asset:prefabs/p?dl=bundle:sa-bundle&"), "a landscape asset is keyed relative to Resources_Landscape on a desktop platform");
			Check(landscapeOnLinux.Count == 1 && landscapeOnLinux[0].EndsWith("&p=icebergtest/assetbundles/resources_landscape"), "its path prefix still rebuilds the asset path");
			Check(GenerateManifest.EntryLines(portrait, "standalonelinux64").Count == 0, "a portrait asset is not in a desktop manifest");
			List<string> portraitOnAndroid = GenerateManifest.EntryLines(portrait, "android");
			Check(portraitOnAndroid.Count == 1 && portraitOnAndroid[0].StartsWith("asset:prefabs/q?dl=bundle:sa-bundle&"), "a portrait asset is keyed relative to Resources_Portrait on Android");
			Check(GenerateManifest.EntryLines(landscape, "android").Count == 0, "a landscape asset is not in an Android manifest");
			List<string> plainLines = GenerateManifest.EntryLines(plain, "android");
			Check(plainLines.Count == 1 && plainLines[0].StartsWith("asset:plain/r?"), "an asset in no orientation folder is unaffected");
		}
		finally
		{
			if (online != null) s.RemoveGroup(online);
			AssetDatabase.DeleteAsset("Assets/IcebergTest");
		}
	}

	// The checks create scratch groups, labels and folders in the real project: none may be left behind.
	private static void LeavesSettingsAsFound()
	{
		AddressableAssetSettings s = AddressableAssetSettingsDefaultObject.GetSettings(true);
		Check(!s.GetLabels().Any(label => label.Contains("selftest")), "no scratch label is left in the Addressables settings");
		Check(!s.groups.Any(group => group != null && group.Name.Contains("selftest")), "no scratch group is left in the Addressables settings");
		Check(!Directory.Exists("Assets/IcebergTest"), "no scratch assets are left in the project");
	}

	// Final review: a scene whose content failed must not announce TransitionComplete; a build must not ship a manifest the
	// generator failed to write (it logs and swallows its errors).
	private static void FinalReviewFixes()
	{
		string transition = File.ReadAllText(Path.Combine(Application.dataPath, "Game/Scripts/ClubPenguin/SceneTransitionService.cs"));
		Check(Regex.IsMatch(transition, "if \\(!contentLoadFailed\\)\\s*\\{[^}]*TransitionComplete"), "TransitionComplete is only dispatched when no scene content failed");
		Check(Regex.IsMatch(transition, "contentLoadFailed = true;"), "a content failure marks the transition");

		string path = Path.Combine(Path.GetTempPath(), "iceberg-manifest-" + Guid.NewGuid().ToString("N") + ".txt");
		try
		{
			DateTime now = DateTime.UtcNow;
			Check(!IcebergBuild.ManifestWasWritten(path, now.AddMinutes(-1)), "a missing manifest file was not written");
			File.WriteAllText(path, "x");
			Check(IcebergBuild.ManifestWasWritten(path, now.AddMinutes(-1)), "a file written after the build started counts");
			Check(!IcebergBuild.ManifestWasWritten(path, now.AddMinutes(5)), "a file older than the build start is stale");
		}
		finally
		{
			if (File.Exists(path)) File.Delete(path);
		}
		string build = File.ReadAllText(Path.Combine(Application.dataPath, "Editor/Iceberg/IcebergBuild.cs"));
		Check(build.Contains("ManifestWasWritten(") && build.Contains("stale"), "the build engine refuses a stale manifest");
	}

	// A scene swap (igloo, lots) must not leave the player in neither scene when a new part's content can't be downloaded:
	// every new part is prepared (downloaded) before anything is unloaded.
	private static void SwapSafety()
	{
		string buildScene = System.IO.Path.GetFileNameWithoutExtension(EditorBuildSettings.scenes.First(scene => scene.enabled).path);
		Func<string, bool> savedInBuild = ContentSceneLoader.InBuildCheck;
		ContentSceneLoader.InBuildCheck = name => name == buildScene;
		try
		{
		ContentSceneOperation inBuild = ContentSceneLoader.PrepareAsync(buildScene);
		Check(inBuild.IsDone && !inBuild.Failed, "PrepareInBuildSceneIsDone: a scene in Build Settings needs nothing downloaded");
		ContentSceneOperation unknown = ContentSceneLoader.PrepareAsync("NoSuchScene_" + Guid.NewGuid().ToString("N"));
		Check(unknown.IsDone && unknown.Failed && unknown.Error.Contains("NoSuchScene_"), "PrepareUnknownSceneFails: the error names the scene (" + unknown.Error + ")");

		var current = new HashSet<string> { "Igloo", "IglooUI" };
		var target = new HashSet<string> { "IglooLot", "IglooUI" };
		SceneSwapPlan plan = SceneSwapPlan.Compute(current, target);
		Check(plan.HasCommon && string.Join(",", plan.ToUnload) == "Igloo" && string.Join(",", plan.ToLoad) == "IglooLot", "SwapPlanParts: the common part stays, the rest unloads and loads (" + string.Join(",", plan.ToUnload) + " / " + string.Join(",", plan.ToLoad) + ")");
		Check(!SceneSwapPlan.Compute(new HashSet<string> { "A" }, new HashSet<string> { "B" }).HasCommon, "SwapPlanParts: no common part is reported");

		var calls = new List<string>();
		Func<string, ContentSceneOperation> prepareOk = part => { calls.Add("prepare " + part); return ContentSceneLoader.PrepareAsync(buildScene); };
		Func<string, ContentSceneOperation> prepareFailsOnLot = part => { calls.Add("prepare " + part); return part == "IglooLot" ? ContentSceneOperation.Failing("download failed") : ContentSceneLoader.PrepareAsync(buildScene); };
		Func<string, System.Collections.IEnumerator> unload = part => UnloadRecorder(calls, part);

		SceneSwapPlan.Outcome failed = new SceneSwapPlan.Outcome();
		string failedPart = null;
		Drain(SceneSwapPlan.PrepareThenUnload(plan, prepareFailsOnLot, unload, (part, error) => failedPart = part + ": " + error, failed));
		Check(failed.Failed && failedPart == "IglooLot: download failed" && !calls.Any(c => c.StartsWith("unload")), "SwapPrepareFailureUnloadsNothing: a part that can't be downloaded leaves the current scene alone (" + string.Join(";", calls) + ")");

		calls.Clear();
		SceneSwapPlan.Outcome good = new SceneSwapPlan.Outcome();
		Drain(SceneSwapPlan.PrepareThenUnload(plan, prepareOk, unload, (part, error) => { }, good));
		Check(!good.Failed && string.Join(";", calls) == "prepare IglooLot;unload Igloo", "SwapPrepareThenUnload: every new part is prepared before anything is unloaded (" + string.Join(";", calls) + ")");
		}
		finally
		{
			ContentSceneLoader.InBuildCheck = savedInBuild;
		}
	}

	// A room loaded in Single mode wipes out scenes that finished before it, so its decorations must start after it.
	private static void RoomBeforeDecorations()
	{
		int polls = 0, waits = 0;
		System.Collections.IEnumerator single = RoomLoadOrder.WaitForRoom(LoadSceneMode.Single, () => ++polls > 3, () => waits++);
		int frames = 0;
		while (frames < 100 && single.MoveNext()) frames++;
		Check(frames == 3 && waits == 3, "RoomFirstSingle: extra scenes wait until the room is loaded (" + frames + " frames)");
		Check(!RoomLoadOrder.WaitForRoom(LoadSceneMode.Single, () => ContentSceneOperation.Failing("no room").IsDone, () => { }).MoveNext(), "RoomFirstFailed: a room that failed to load is not waited for");
		Check(!RoomLoadOrder.WaitForRoom(LoadSceneMode.Additive, () => false, () => { }).MoveNext(), "RoomFirstAdditive: a scene swap doesn't wait");

		string source = File.ReadAllText(Path.Combine(Application.dataPath, "Game/Scripts/ClubPenguin/SceneTransitionService.cs"));
		int room = source.IndexOf("loadAvailableScene(sceneName, allowActivation, mainSceneLoadingMode);");
		int wait = source.IndexOf("RoomLoadOrder.WaitForRoom(mainSceneLoadingMode");
		int extras = source.IndexOf("loadAvailableScene(additiveScene, allowActivation, LoadSceneMode.Additive);");
		Check(room >= 0 && wait > room && extras > wait, "RoomFirstOrder: the transition loads the room, waits, then loads the extra scenes");

		string[] own = { "BaseIgloo" };
		Check(RoomLoadOrder.RoomNeeds("Town", new string[0], "Town") && RoomLoadOrder.RoomNeeds("DefaultIgloo", own, "BaseIgloo"), "RoomNeeds: a room can't open without itself or its own scenes");
		Check(!RoomLoadOrder.RoomNeeds("Town", new string[0], "Holiday2025_Town_Decorations") && !RoomLoadOrder.RoomNeeds("Town", null, "Holiday2025_Town_Decorations"), "RoomNeedsNoParty: party decorations that can't be downloaded don't close the room");
		int optional = source.IndexOf("if (loadRequest.Operation.Failed && !roomNeeds(sceneName, loadRequest.Name))");
		int cancel = source.IndexOf("onSceneContentFailed(loadRequest.Name, loadRequest.Operation.Error);");
		Check(optional >= 0 && cancel > optional, "RoomNeedsUsed: the transition asks before it cancels a trip");
		int download = source.IndexOf("yield return waitForDownload(additiveScene, downloads, result);");
		Check(download > wait && extras > download, "DownloadBeforeLoad: an extra scene is only loaded once its download is in");
		string zones = File.ReadAllText(Path.Combine(Application.dataPath, "Game/Scripts/ClubPenguin/ZoneTransitionService.cs"));
		int back = source.IndexOf("GoBackToLeftRoom(currentScene)");
		Check(back >= 0 && source.IndexOf("Service.Get<ZoneTransitionService>().CancelTransition();") > back, "GoBack: a room that can't be loaded starts a normal trip back, which the server knows about");
		Check(zones.Split(new[] { "LoadZone(leftZone, " }, StringSplitOptions.None).Length == 4, "GoBackEverywhere: on desktop, web and phone apps");
	}

	// A download that stopped is given up after 30 s; one that is slow, or waits its turn, never is.
	private static void StalledDownloads()
	{
		DownloadStall stall = new DownloadStall();
		float waited = 0f;
		while (waited < 60f && !stall.Tick(0f, false, 0, 0.1f)) waited += 0.1f;
		Check(waited > 29f && waited < 31f, "StallStopped: no progress is given up after 30 s (" + waited + ")");

		stall = new DownloadStall();
		bool stopped = false;
		for (int i = 0; i < 6000; i++) stopped |= stall.Tick(i / 250 / 100f, false, 0, 0.1f);
		Check(!stopped, "StallSlow: 1% every 25 s goes on for 10 minutes");

		stall = new DownloadStall();
		stopped = false;
		for (int i = 0; i < 6000; i++) stopped |= stall.Tick(0f, true, (ulong)(i / 100), 0.1f);
		Check(!stopped, "StallQueued: waiting behind packs that move is not a stop");
		for (int i = 0; i < 400; i++) stopped |= stall.Tick(0f, true, 60, 0.1f);
		Check(stopped, "StallQueueStopped: waiting behind packs that stopped is");

		stall = new DownloadStall();
		stall.Tick(0.5f, false, 0, 0.1f);
		for (waited = 0f; waited < 60f && !stall.Tick(waited < 20f ? 0.5f : 0f, false, 0, 0.1f);) waited += 0.1f;
		Check(waited > 29f && waited < 31f, "StallRetry: a retry that gets nothing doesn't start the 30 s again (" + waited + ")");

		stall = new DownloadStall();
		stopped = false;
		for (int i = 0; i < 100; i++) stopped |= stall.Tick(0f, false, 0, 60f);
		Check(!stopped, "StallBackground: 100 long frames in a background tab count as 25 s");
	}

	private static System.Collections.IEnumerator UnloadRecorder(List<string> calls, string part)
	{
		calls.Add("unload " + part);
		yield break;
	}

	private static void Drain(System.Collections.IEnumerator routine)
	{
		int guard = 0;
		while (routine.MoveNext() && guard++ < 1000)
		{
			object current = routine.Current;
			if (current is System.Collections.IEnumerator)
			{
				Drain((System.Collections.IEnumerator)current);
			}
			if (current is CustomYieldInstruction)
			{
				while (((CustomYieldInstruction)current).keepWaiting && guard++ < 1000) { }
			}
		}
	}
}

