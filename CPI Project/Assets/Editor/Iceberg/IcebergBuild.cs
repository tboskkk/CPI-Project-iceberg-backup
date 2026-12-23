using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Disney.Kelowna.Common;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Build;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.Build.Reporting;
using UnityEngine;

// packs.json, which a base upload carries and the server validates: the content version the rows get, and each pack's size.
public static class PacksJson
{
	private static readonly Regex contentVersionPattern = new Regex("^[0-9a-f]{40}$");
	private static readonly Regex packLabelPattern = new Regex("^pack:[a-z0-9][a-z0-9-]{0,39}$");

	public static string Build(string contentVersion, IEnumerable<(string label, long bytes)> packs)
	{
		if (contentVersion == null || !contentVersionPattern.IsMatch(contentVersion))
		{
			throw new ArgumentException("contentVersion must be 40 lowercase hex characters");
		}
		StringBuilder json = new StringBuilder("{\"contentVersion\":\"" + contentVersion + "\",\"packs\":[");
		bool first = true;
		foreach ((string label, long bytes) pack in packs)
		{
			if (pack.label == null || !packLabelPattern.IsMatch(pack.label))
			{
				throw new ArgumentException("bad pack label: " + pack.label);
			}
			if (pack.bytes < 0)
			{
				throw new ArgumentException("negative size for " + pack.label);
			}
			json.Append(first ? "" : ",").Append("{\"label\":\"").Append(pack.label).Append("\",\"bytes\":").Append(pack.bytes).Append('}');
			first = false;
		}
		return json.Append("]}").ToString();
	}

	// Each online group's size: the sum of its built bundle files (<group>_*.bundle) in the folder. Packs come in label order;
	// a group with nothing built isn't a pack.
	public static List<(string label, long bytes)> Measure(string bundleFolder, AddressableAssetSettings settings)
	{
		List<(string label, long bytes)> packs = new List<(string label, long bytes)>();
		foreach (AddressableAssetGroup group in settings.groups.Where(ContentProfiles.IsOnlineGroup))
		{
			string prefix = group.Name.ToLowerInvariant() + "_";
			long bytes = Directory.GetFiles(bundleFolder, "*.bundle")
				.Where(file => Path.GetFileName(file).StartsWith(prefix, StringComparison.Ordinal))
				.Sum(file => new FileInfo(file).Length);
			if (bytes > 0)
			{
				packs.Add((ContentProfiles.PackLabel(group.Name.Substring("online-".Length)), bytes));
			}
		}
		return packs.OrderBy(pack => pack.label, StringComparer.Ordinal).ToList();
	}
}

// The build engine under the Iceberg ship-build tooling: select the profile, build Addressables and the manifest, build
// the player, and for an Online build lay out the base content for upload (Plan C wraps this with the git check, zip, upload
// and verification).
//   Unity -batchmode -nographics -quit -buildTarget <Platform> -projectPath <proj> -executeMethod IcebergBuild.BuildPlayerFromArgs -mode online|offline -platform StandaloneLinux64 -out <folder> -logFile <log>
public static class IcebergBuild
{
	// The Addressables settings and the client_info stamp are put back when the build ends (player and base included: both
	// read the stamp), so a build leaves the tree as it found it except for the regenerated manifest, which is committed on purpose.
	// An Online build needs the player's server URL (https unless the debug menu is in the build); see BakedServer.
	public static void BuildPlayer(string mode, string platform, string outDir, string serverUrl, bool debugMenu, string contentVersion = null)
	{
		if (ClientInfo.IsOnlineMode(mode))
		{
			string urlError = BakedServer.UrlError(serverUrl, debugMenu);
			if (urlError != null)
			{
				throw new ArgumentException("Server URL: " + urlError);
			}
		}
		using (ProjectStateGuard.Snapshot())
		{
			WithInsecureHttp(InsecureHttpFor(mode, serverUrl), () => BuildPlayerUnguarded(mode, platform, outDir, serverUrl, debugMenu, contentVersion));
		}
	}

	// ProjectStateGuard puts ProjectSettings.asset back on disk but not the editor's in-memory PlayerSettings, which a later
	// save would write out again: so the setting is restored here, even when the build throws.
	internal static void WithInsecureHttp(bool allow, Action build)
	{
		InsecureHttpOption previous = PlayerSettings.insecureHttpOption;
		try
		{
			if (allow)
			{
				PlayerSettings.insecureHttpOption = InsecureHttpOption.AlwaysAllowed;
			}
			build();
		}
		finally
		{
			PlayerSettings.insecureHttpOption = previous;
		}
	}

	// Only an Online build that bakes an http server (allowed only with the debug menu) may make plain HTTP requests.
	internal static bool InsecureHttpFor(string mode, string serverUrl)
	{
		return ClientInfo.IsOnlineMode(mode) && serverUrl != null && serverUrl.Trim().StartsWith("http://", StringComparison.OrdinalIgnoreCase);
	}

	private static void BuildPlayerUnguarded(string mode, string platform, string outDir, string serverUrl, bool debugMenu, string contentVersion)
	{
		if (mode != "online" && mode != "offline")
		{
			throw new ArgumentException("mode must be online or offline: " + mode);
		}
		BuildTarget target = ParseTarget(platform);
		if (EditorUserBuildSettings.activeBuildTarget != target)
		{
			throw new InvalidOperationException("The editor's build target is " + EditorUserBuildSettings.activeBuildTarget + ", not " + target + ": start Unity with -buildTarget " + target + ".");
		}
		bool online = ClientInfo.IsOnlineMode(mode);

		// Nothing left over from an earlier build may end up in the base content.
		string serverData = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "ServerData", target.ToString()));
		if (Directory.Exists(serverData))
		{
			Directory.Delete(serverData, true);
		}
		GenerateAddressables.Build(mode, serverUrl, debugMenu);
		DateTime manifestStarted = DateTime.UtcNow.AddSeconds(-1);
		GenerateManifest.GenerateManifestFile(contentVersion);
		// The generator logs and swallows its own errors: a failed run would leave the previous manifest in the player and base.
		if (!ManifestWasWritten(Path.Combine(Application.dataPath, "Game", "Resources", "Configuration", "ContentVersion.txt"), manifestStarted))
		{
			throw new InvalidOperationException("The content manifest was not regenerated (the generator reported an error): refusing to build with a stale one.");
		}
		AssetDatabase.SaveAssets();

		string playerPath = PlayerPath(outDir, target);
		BuildReport report;
		using (WebGLIntroVideo.LeaveOut(target))
		using (WebGLMeshData.LeaveOutUnused(target))
		{
			report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
			{
				scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray(),
				locationPathName = playerPath,
				target = target,
				options = BuildOptions.None
			});
		}
		if (report.summary.result != BuildResult.Succeeded)
		{
			throw new InvalidOperationException("The player build " + report.summary.result + " with " + report.summary.totalErrors + " errors.");
		}
		Debug.Log("Player built: " + playerPath + " (" + report.summary.totalSize + " bytes)");
		if (online)
		{
			string folder = WriteBase(outDir, target, serverData);
			Debug.Log("Base content written: " + folder);
		}
	}

	// True when the file exists and was written at or after since (UTC). ContentVersion.txt is the generator's last write.
	public static bool ManifestWasWritten(string path, DateTime since)
	{
		return File.Exists(path) && File.GetLastWriteTimeUtc(path) >= since;
	}

	// <outDir>/base/<Platform>/: the remote catalog and bundles, content_state.bin and packs.json, as the server's base upload takes them.
	private static string WriteBase(string outDir, BuildTarget target, string serverData)
	{
		string folder = Path.Combine(outDir, "base", target.ToString());
		if (Directory.Exists(folder))
		{
			Directory.Delete(folder, true);
		}
		Directory.CreateDirectory(folder);
		foreach (string file in Directory.GetFiles(serverData))
		{
			File.Copy(file, Path.Combine(folder, Path.GetFileName(file)));
		}
		File.Copy(ContentUpdateScript.GetContentStateDataPath(false), Path.Combine(folder, "content_state.bin"));
		string contentVersion = File.ReadAllText(Path.Combine(Application.dataPath, "Game", "Resources", "Configuration", "ContentVersion.txt")).Trim();
		WritePackMetadata(folder, contentVersion, true);
		return folder;
	}

	// packs.json and parties.json for a folder of built bundles (a base or a content update). A base holds every pack, so the
	// catalog is checked against the packs actually built (the server drops any party naming a pack the release lacks). An update
	// holds only what changed; the server adds the base's packs, so it is checked against every online group in the project.
	internal static void WritePackMetadata(string folder, string contentVersion, bool isBase)
	{
		var packs = PacksJson.Measure(folder, AddressableAssetSettingsDefaultObject.GetSettings(true));
		PartyCatalog catalog = PartyCatalog.Load();
		HashSet<string> known = isBase ? new HashSet<string>(packs.Select(pack => pack.label)) : PartiesJson.ProjectPackLabels();
		List<string> errors = PartiesJson.Validate(catalog, known, PartiesJson.DateAssetInProject);
		if (errors.Count > 0)
		{
			throw new InvalidOperationException("The party catalog can't ship: " + string.Join("; ", errors));
		}
		File.WriteAllText(Path.Combine(folder, "packs.json"), PacksJson.Build(contentVersion, packs));
		File.WriteAllText(Path.Combine(folder, "parties.json"), PartiesJson.Build(contentVersion, catalog));
	}

	// The headless twin of Iceberg/Ship Client Build (flags: see ShipArgs). The process exits when the job ends, 0 only if
	// every platform built and the upload (if asked for) worked.
	public static void ShipFromArgs()
	{
		try
		{
			ShipRunner.Begin(ShipArgs.Parse(Environment.GetCommandLineArgs()), true);
		}
		catch (Exception e)
		{
			Debug.LogError("Ship refused: " + e.Message);
			EditorApplication.Exit(1);
		}
	}

	// The headless twin of Iceberg/Build Content Update (flags: see UpdateArgs).
	public static void ContentUpdateFromArgs()
	{
		try
		{
			BuildContentUpdate.Begin(UpdateArgs.Parse(Environment.GetCommandLineArgs()), true);
		}
		catch (Exception e)
		{
			Debug.LogError("Content update refused: " + e.Message);
			EditorApplication.Exit(1);
		}
	}

	public static void BuildPlayerFromArgs()
	{
		try
		{
			string[] all = Environment.GetCommandLineArgs();
			BuildPlayer(Argument("-mode"), Argument("-platform"), Argument("-out"), all.Contains("-server-url") ? Argument("-server-url") : null, all.Contains("-debug-menu"), all.Contains("-content-version") ? Argument("-content-version") : null);
			EditorApplication.Exit(0);
		}
		catch (Exception e)
		{
			Debug.LogError("Build failed: " + e);
			EditorApplication.Exit(1);
		}
	}

	private static string Argument(string name)
	{
		string[] args = Environment.GetCommandLineArgs();
		for (int i = 0; i < args.Length - 1; i++)
		{
			if (args[i] == name)
			{
				return args[i + 1];
			}
		}
		throw new ArgumentException("missing argument " + name);
	}

	internal static BuildTarget ParseTarget(string platform)
	{
		switch (platform)
		{
		case "StandaloneLinux64":
			return BuildTarget.StandaloneLinux64;
		case "StandaloneWindows64":
			return BuildTarget.StandaloneWindows64;
		case "Android":
			return BuildTarget.Android;
		default:
			throw new ArgumentException("platform must be StandaloneLinux64, StandaloneWindows64 or Android: " + platform);
		}
	}

	// Each platform builds into its own folder: Linux and Windows players both have a CPIsland_Data and would overwrite each other.
	internal static string PlayerPath(string outDir, BuildTarget target)
	{
		return Path.Combine(outDir, "player", target.ToString(), PlayerFileName(target));
	}

	internal static string PlayerFileName(BuildTarget target)
	{
		switch (target)
		{
		case BuildTarget.StandaloneWindows64:
			return "CPIsland.exe";
		case BuildTarget.Android:
			return "CPIsland.apk";
		default:
			return "CPIsland.x86_64";
		}
	}
}
