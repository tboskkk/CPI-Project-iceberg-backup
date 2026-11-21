using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using Debug = UnityEngine.Debug;

// Checks for the Iceberg release tooling (Plan C). Headless: tools/iceberg-checks.sh IcebergReleaseChecks.
// In a open editor: IcebergReleaseChecks.RunInEditor() (returns the summary; never exits the editor).
public static class IcebergReleaseChecks
{
	private static int failures;
	private static readonly StringBuilder report = new StringBuilder();

	private static void Check(bool ok, string what)
	{
		string line = (ok ? "CHECK OK: " : "CHECK FAILED: ") + what;
		Debug.Log(line);
		report.AppendLine(line);
		if (!ok) failures++;
	}

	public static void Run()
	{
		RunInEditor();
		if (UnityEngine.Application.isBatchMode)
		{
			EditorApplication.Exit(failures == 0 ? 0 : 1);
		}
	}

	public static string RunInEditor()
	{
		failures = 0;
		report.Clear();
		// ICEBERG_CHECKS=UpdateChecks,ShipJobChecks runs only those groups (the full set builds twice and takes a while).
		string only = Environment.GetEnvironmentVariable("ICEBERG_CHECKS");
		var groups = new System.Collections.Generic.List<KeyValuePair<string, Action>>
		{
			new KeyValuePair<string, Action>("GuardChecks", GuardChecks),
			new KeyValuePair<string, Action>("GeneratorLeavesTreeClean", GeneratorLeavesTreeClean),
			new KeyValuePair<string, Action>("PreflightDirty", PreflightDirty),
			new KeyValuePair<string, Action>("PreflightVersion", PreflightVersion),
			new KeyValuePair<string, Action>("ZeroDiffTwoRuns", ZeroDiffTwoRuns),
			new KeyValuePair<string, Action>("ShipJobChecks", ShipJobChecks),
			new KeyValuePair<string, Action>("UploaderChecks", UploaderChecks),
			new KeyValuePair<string, Action>("SettingsEnvChecks", SettingsEnvChecks),
			new KeyValuePair<string, Action>("VerifyChecks", VerifyChecks),
			new KeyValuePair<string, Action>("ShipRunnerChecks", ShipRunnerChecks),
			new KeyValuePair<string, Action>("UpdateChecks", UpdateChecks),
			new KeyValuePair<string, Action>("ReviewFixChecks", ReviewFixChecks),
			new KeyValuePair<string, Action>("ShipServerUrl", ShipServerUrl),
			new KeyValuePair<string, Action>("PartyCatalogChecks", PartyCatalogChecks),
		};
		try
		{
			foreach (var group in groups)
			{
				if (string.IsNullOrEmpty(only) || only.Split(',').Contains(group.Key))
				{
					group.Value();
				}
			}
		}
		catch (Exception e)
		{
			Debug.LogException(e);
			report.AppendLine("EXCEPTION: " + e);
			failures++;
		}
		Debug.Log("CHECKS DONE failures=" + failures);
		report.AppendLine("CHECKS DONE failures=" + failures);
		return report.ToString();
	}

	// Online ships bake the player's server URL (see BakedServer); the inputs must parse, be refused when bad, and survive
	// the job being saved and reloaded across a build-target switch.
	private static void ShipServerUrl()
	{
		ShipArgs with = ShipArgs.Parse(new[] { "-mode", "online", "-out", "/o", "-server-url", "https://a.b", "-debug-menu" });
		Check(with.ServerUrl == "https://a.b" && with.DebugMenu, "ShipServerUrl: -server-url and -debug-menu are parsed");
		ShipArgs without = ShipArgs.Parse(new[] { "-mode", "online", "-out", "/o" });
		Check(without.ServerUrl == null && !without.DebugMenu, "ShipServerUrl: without them there is no URL and no debug menu");

		string repo = TempFolder();
		try
		{
			Action<string> git = args => { Process.Start(new ProcessStartInfo("git", "-C \"" + repo + "\" " + args) { UseShellExecute = false, RedirectStandardOutput = true }).WaitForExit(); };
			git("init -q"); git("config user.email t@t"); git("config user.name t");
			File.WriteAllText(Path.Combine(repo, "a.txt"), "1");
			git("add ."); git("commit -q -m init");
			FreshScene();
			Func<string[], List<string>> urlRefusals = argv => ShipRunner.Refusals(ShipArgs.Parse(argv), repo, "1.17.2.1").Where(r => r.StartsWith("Server URL")).ToList();
			Check(urlRefusals(new[] { "-mode", "online", "-out", "/o" }).Count == 1, "ShipServerUrl: an Online ship without a URL is refused");
			Check(urlRefusals(new[] { "-mode", "online", "-out", "/o", "-server-url", "http://a.b" }).Count == 1, "ShipServerUrl: http without the debug menu is refused");
			Check(urlRefusals(new[] { "-mode", "online", "-out", "/o", "-server-url", "http://a.b", "-debug-menu" }).Count == 0, "ShipServerUrl: http with the debug menu is accepted");
			Check(urlRefusals(new[] { "-mode", "online", "-out", "/o", "-server-url", "https://a.b" }).Count == 0, "ShipServerUrl: https without the debug menu is accepted");
			Check(urlRefusals(new[] { "-mode", "offline", "-out", "/o" }).Count == 0, "ShipServerUrl: an Offline ship needs no URL");
		}
		finally
		{
			Directory.Delete(repo, true);
		}

		ShipJob job = ShipJob.Create("online", new[] { "Android" }, "/o", false, "1.17.2.1");
		job.ServerUrl = "http://172.16.1.202:3055";
		job.DebugMenu = true;
		ShipJob back = UnityEngine.JsonUtility.FromJson<ShipJob>(UnityEngine.JsonUtility.ToJson(job));
		Check(back.ServerUrl == "http://172.16.1.202:3055" && back.DebugMenu, "ShipServerUrl: the URL and the flag survive the saved job (target-switch resume)");
		Check(System.Text.RegularExpressions.Regex.IsMatch(job.ContentVersion ?? "", "^[0-9a-f]{40}$") && back.ContentVersion == job.ContentVersion, "ShipServerUrl: a job picks one content version for all its platforms and keeps it across the reload");
	}

	// ---- helpers ----
	// A build refuses (with a modal "Unsaved Scenes" dialog) while a scene is dirty. Checks that build start from an empty,
	// unsaved scratch scene; NewScene replaces the open one without asking.
	private static void FreshScene()
	{
		EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
	}

	internal static string RepoRoot()
	{
		return Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", ".."));
	}

	internal static string Git(string args)
	{
		ProcessStartInfo info = new ProcessStartInfo("git", "-C \"" + RepoRoot() + "\" " + args) { RedirectStandardOutput = true, UseShellExecute = false };
		using (Process p = Process.Start(info))
		{
			string output = p.StandardOutput.ReadToEnd();
			p.WaitForExit();
			return output;
		}
	}

	private static string TempFolder()
	{
		string folder = Path.Combine(Path.GetTempPath(), "iceberg-release-checks-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(folder);
		return folder;
	}

	// ---- Task 1 ----
	private static void GuardChecks()
	{
		string folder = TempFolder();
		try
		{
			string existing = Path.Combine(folder, "a.asset");
			File.WriteAllText(existing, "original");
			Directory.CreateDirectory(Path.Combine(folder, "sub"));
			File.WriteAllText(Path.Combine(folder, "sub", "b.asset"), "bee");
			using (ProjectStateGuard guard = ProjectStateGuard.Snapshot(folder))
			{
				Check(guard.IsClean, "GuardIsCleanFlag: clean right after the snapshot");
				File.WriteAllText(existing, "changed");
				File.WriteAllText(Path.Combine(folder, "new.asset"), "created");
				Directory.CreateDirectory(Path.Combine(folder, "newdir"));
				File.WriteAllText(Path.Combine(folder, "newdir", "c.asset"), "c");
				Check(!guard.IsClean, "GuardIsCleanFlag: dirty after edits");
			}
			Check(File.ReadAllText(existing) == "original", "GuardRestoresEditedFile");
			Check(!File.Exists(Path.Combine(folder, "new.asset")) && !Directory.Exists(Path.Combine(folder, "newdir")), "GuardRemovesCreatedFiles");
			Check(File.ReadAllText(Path.Combine(folder, "sub", "b.asset")) == "bee", "GuardKeepsUntouchedFiles");
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	// The spike showed one offline generator run dirties AddressableAssetSettings.asset (group order, this machine's profile
	// paths) and client_info.asset (platform, content mode). With the guard around the run, the tree must stay clean.
	private static void GeneratorLeavesTreeClean()
	{
		FreshScene();
		string[] guarded = { ProjectStateGuard.AddressablesFolder, ProjectStateGuard.ClientInfoAsset };
		string before = Git("status --porcelain -- \"CPI Project/" + guarded[0] + "\" \"CPI Project/" + guarded[1] + "\"");
		using (ProjectStateGuard guard = ProjectStateGuard.Snapshot())
		{
			GenerateAddressables.Build("offline");
			GenerateAddressables.Build("online");
			Check(!guard.IsClean, "GeneratorLeavesTreeClean: the generator really dirties the tree (guard sees it)");
		}
		string after = Git("status --porcelain -- \"CPI Project/" + guarded[0] + "\" \"CPI Project/" + guarded[1] + "\"");
		Check(before == after, "GeneratorLeavesTreeClean: tree unchanged after offline+online runs (before='" + before.Trim() + "' after='" + after.Trim() + "')");
	}

	// ---- Task 2 ----
	private static void PreflightDirty()
	{
		string repo = TempFolder();
		try
		{
			Action<string> git = args => { Process.Start(new ProcessStartInfo("git", "-C \"" + repo + "\" " + args) { UseShellExecute = false, RedirectStandardOutput = true }).WaitForExit(); };
			git("init -q");
			git("config user.email t@t");
			git("config user.name t");
			File.WriteAllText(Path.Combine(repo, ".gitignore"), "ignored.txt\n");
			File.WriteAllText(Path.Combine(repo, "tracked.txt"), "one");
			File.WriteAllText(Path.Combine(repo, "staged.txt"), "one");
			git("add .");
			git("commit -q -m init");
			Check(ShipPreflight.DirtyFiles(repo).Count == 0, "PreflightDirty: clean repo lists nothing");
			File.WriteAllText(Path.Combine(repo, "tracked.txt"), "two");
			File.WriteAllText(Path.Combine(repo, "untracked.txt"), "new");
			File.WriteAllText(Path.Combine(repo, "staged.txt"), "two");
			git("add staged.txt");
			File.WriteAllText(Path.Combine(repo, "ignored.txt"), "ignored");
			string joined = string.Join("|", ShipPreflight.DirtyFiles(repo));
			Check(joined.Contains("tracked.txt") && joined.Contains("untracked.txt") && joined.Contains("staged.txt"), "PreflightDirty: modified, untracked and staged files are listed (" + joined + ")");
			Check(!joined.Contains("ignored.txt"), "PreflightDirty: an ignored file is not listed");
		}
		finally
		{
			ForceDelete(repo);
		}
	}

	private static void ForceDelete(string folder)
	{
		foreach (string file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
		{
			File.SetAttributes(file, FileAttributes.Normal);
		}
		Directory.Delete(folder, true);
	}

	private static void PreflightVersion()
	{
		Check(ShipPreflight.VersionError("1.17.2", "online") != null && ShipPreflight.VersionError("1.17.2", "online").Contains("4-part"), "PreflightVersion: 3-part Online is refused with the 4-part message");
		Check(ShipPreflight.VersionError("1.17.2.1", "online") == null, "PreflightVersion: 4-part Online is fine");
		Check(ShipPreflight.VersionError("1.17.2", "offline") == null, "PreflightVersion: 3-part Offline is fine");
		Check(ShipPreflight.VersionError("1.17.2.x", "online") != null, "PreflightVersion: non-numeric part is refused");
		Check(ShipPreflight.VersionError("", "offline") != null, "PreflightVersion: empty version is refused");
	}

	// Two generator runs in a row must leave the same working tree (spec 5.4): the generator only writes what really differs.
	// Everything it may touch is guarded, so the check itself leaves the tree as it found it.
	private static void ZeroDiffTwoRuns()
	{
		FreshScene();
		string[] touched = { ProjectStateGuard.AddressablesFolder, ProjectStateGuard.ClientInfoAsset, "Assets/Generated/Resources/Configuration/embedded_content_manifest.txt", "Assets/Game/Resources/Configuration/ContentVersion.txt" };
		string[] outputs = { "CPI Project/Assets/AddressableAssetsData", "CPI Project/Assets/Generated", "CPI Project/Assets/Game/Resources/Configuration" };
		string Diff()
		{
			// The content version is a SHA-1 of the build time, new every run on purpose (spec 5.4: committed with the release).
			string diff = Git("diff -- \"" + string.Join("\" \"", outputs) + "\"");
			diff = System.Text.RegularExpressions.Regex.Replace(diff, "^index .*$", "", System.Text.RegularExpressions.RegexOptions.Multiline);
			return System.Text.RegularExpressions.Regex.Replace(diff, "[0-9a-f]{40}", "<content-version>");
		}
		string FirstDifference(string x, string y)
		{
			string[] lx = x.Split('\n'), ly = y.Split('\n');
			for (int i = 0; i < Math.Min(lx.Length, ly.Length); i++)
			{
				if (lx[i] != ly[i])
				{
					return "line " + i + ": '" + lx[i].Trim() + "' vs '" + ly[i].Trim() + "'";
				}
			}
			return "lengths " + lx.Length + " vs " + ly.Length;
		}
		using (ProjectStateGuard.Snapshot(touched.Where(path => File.Exists(Path.Combine(UnityEngine.Application.dataPath, "..", path)) || Directory.Exists(Path.Combine(UnityEngine.Application.dataPath, "..", path))).ToArray()))
		{
			GenerateAddressables.Build("offline");
			GenerateManifest.GenerateManifestFile();
			string first = Diff();
			GenerateAddressables.Build("offline");
			GenerateManifest.GenerateManifestFile();
			string second = Diff();
			Check(first == second, "ZeroDiffTwoRuns: the diff after run 1 equals the diff after run 2" + (first == second ? "" : " (" + FirstDifference(first, second) + ")"));
			string paths = Git("diff --name-only -- \"" + string.Join("\" \"", outputs) + "\"");
			bool onlyExpected = paths.Split('\n').Where(l => l.Trim().Length > 0).All(l => l.Contains("embedded_content_manifest") || l.Contains("ContentVersion.txt") || l.Contains("AddressableAssetsData") || l.Contains("client_info.asset"));
			Check(onlyExpected, "ZeroDiffTwoRuns: only the manifest, content version, Addressables data, client_info change (" + paths.Replace('\n', ' ') + ")");
		}
	}

	// ---- Task 3 ----
	private static ShipJob.StepResult Ok(string platform)
	{
		return new ShipJob.StepResult { Platform = platform, Ok = true, PlayerBytes = 10 };
	}

	private static void ShipJobChecks()
	{
		string folder = TempFolder();
		string savedPath = ShipJob.PathOverride;
		try
		{
			ShipJob.PathOverride = Path.Combine(folder, "job.json");
			string active = "StandaloneLinux64";
			bool reloadOnSwitch = false;
			var built = new System.Collections.Generic.List<string>();
			ShipJob.ActiveTargetName = () => active;
			ShipJob.SwitchTo = platform => { active = platform; return reloadOnSwitch; };
			ShipJob.BuildStep = (mode, platform, outDir) => { built.Add(mode + ":" + platform); return Ok(platform); };
			string[] two = { "StandaloneLinux64", "Android" };

			ShipJob job = ShipJob.Create("offline", two, "/out", false, "1.17.2");
			job.Advance();
			Check(string.Join(",", built) == "offline:StandaloneLinux64,offline:Android" && job.Results.Count == 2 && !File.Exists(ShipJob.JobPath), "JobRunsPlatformsInOrder: both platforms built in order, job file removed when done (" + string.Join(",", built) + ")");

			built.Clear();
			active = "StandaloneLinux64";
			reloadOnSwitch = true;
			job = ShipJob.Create("offline", two, "/out", false, "1.17.2");
			job.Advance();
			Check(built.Count == 1 && File.Exists(ShipJob.JobPath) && job.Index == 1, "JobResumesAtIndexAfterReload: stops at the switch with the job saved at index 1");
			ShipJob resumed = ShipJob.Load();
			resumed.Advance();
			Check(built.Count == 2 && built[1] == "offline:Android" && resumed.Results.Count == 2 && !File.Exists(ShipJob.JobPath), "JobResumesAtIndexAfterReload: the reloaded job builds only the platform that was left, then finishes (" + string.Join(",", built) + ")");

			built.Clear();
			active = "StandaloneLinux64";
			reloadOnSwitch = false;
			ShipJob.BuildStep = (mode, platform, outDir) => platform == "StandaloneLinux64" ? new ShipJob.StepResult { Platform = platform, Ok = false, Error = "boom" } : Ok(platform);
			job = ShipJob.Create("offline", two, "/out", false, "1.17.2");
			job.Advance();
			Check(job.Results.Count == 1 && !job.Results[0].Ok && job.Results[0].Error == "boom" && !File.Exists(ShipJob.JobPath) && job.Failed, "FailedPlatformStopsTheJob: later platforms don't run, the failure is recorded, the job file is gone");

			ShipJob.BuildStep = (mode, platform, outDir) => Ok(platform);
			active = "StandaloneLinux64";
			reloadOnSwitch = true;
			job = ShipJob.Create("offline", two, "/out", false, "1.17.2");
			job.Advance();
			File.WriteAllText(ShipJob.JobPath, File.ReadAllText(ShipJob.JobPath).Replace(job.StartedUtc, DateTime.UtcNow.AddHours(-7).ToString("o")));
			Check(ShipJob.TryResume() == null && !File.Exists(ShipJob.JobPath) && File.Exists(ShipJob.JobPath + ".stale"), "StaleJobNotResumed: a 7 hour old job is renamed .stale and not resumed");
			job = ShipJob.Create("offline", two, "/out", false, "1.17.2");
			job.Advance();
			Check(ShipJob.TryResume() != null, "StaleJobNotResumed: a fresh job is resumed");
			File.Delete(ShipJob.JobPath);

			string secret = "icb_secret_token_value";
			string savedToken = EditorPrefs.GetString("Iceberg.UploadToken", "");
			EditorPrefs.SetString("Iceberg.UploadToken", secret);
			try
			{
				active = "StandaloneLinux64";
				job = ShipJob.Create("offline", two, "/out", true, "1.17.2");
				job.Advance();
				Check(File.Exists(ShipJob.JobPath) && !File.ReadAllText(ShipJob.JobPath).Contains(secret), "JobFileHasNoToken");
				File.Delete(ShipJob.JobPath);
			}
			finally
			{
				EditorPrefs.SetString("Iceberg.UploadToken", savedToken);
			}

			string[] installed = ShipJob.InstalledPlatforms();
			Check(installed.Contains("StandaloneLinux64"), "InstalledPlatformsIncludesActive: " + string.Join(",", installed));
			Check(Throws(() => ShipJob.Start("online", new[] { "StandaloneLinux64" }, "/out", false)) && !File.Exists(ShipJob.JobPath), "StartRefusesThreePartOnlineVersion: no job is written");
		}
		finally
		{
			ShipJob.PathOverride = savedPath;
			ShipJob.ResetInjection();
			ForceDelete(folder);
		}
	}

	private static bool Throws(Action action)
	{
		try { action(); return false; } catch (Exception) { return true; }
	}

	// ---- Task 4 ----
	private static void UploaderChecks()
	{
		string token = "icb_secret_token_value";
		ProcessStartInfo baseInfo = ContentUploader.BuildStartInfo("base", "1.17.2.1", null, "/tmp/base", "https://example.test", token, "/x/cdn-upload.ts", "bun");
		Check(string.Join(" ", baseInfo.ArgumentList) == "/x/cdn-upload.ts https://example.test base 1.17.2.1 /tmp/base", "UploadArgsHaveNoToken: base args are exactly script, server, kind, version, folder (" + string.Join(" ", baseInfo.ArgumentList) + ")");
		ProcessStartInfo releaseInfo = ContentUploader.BuildStartInfo("release", "1.17.2.1", "r1", "/tmp/rel", "https://example.test", token, "/x/cdn-upload.ts", "bun");
		Check(string.Join(" ", releaseInfo.ArgumentList) == "/x/cdn-upload.ts https://example.test release 1.17.2.1 r1 /tmp/rel", "UploadArgsHaveNoToken: release args carry the id before the folder");
		Check(!baseInfo.ArgumentList.Any(a => a.Contains(token)) && !baseInfo.FileName.Contains(token) && baseInfo.Environment["ICEBERG_UPLOAD_TOKEN"] == token, "UploadArgsHaveNoToken: the token is only in the environment");

		var savedSettings = ContentUploader.Settings;
		var savedRun = ContentUploader.RunProcess;
		try
		{
			bool started = false;
			ContentUploader.RunProcess = (info, line) => { started = true; return 0; };
			ContentUploader.Settings = () => ("", token, "/x/cdn-upload.ts");
			UploadResult noUrl = ContentUploader.Upload("base", "1.17.2.1", null, "/tmp/base", s2 => { });
			ContentUploader.Settings = () => ("https://example.test", "", "/x/cdn-upload.ts");
			UploadResult noToken = ContentUploader.Upload("base", "1.17.2.1", null, "/tmp/base", s2 => { });
			ContentUploader.Settings = () => ("https://example.test", token, "");
			UploadResult noTool = ContentUploader.Upload("base", "1.17.2.1", null, "/tmp/base", s2 => { });
			Check(!noUrl.Ok && noUrl.Error.Contains("server URL") && !noToken.Ok && noToken.Error.Contains("token") && !noTool.Ok && noTool.Error.Contains("uploader") && !started, "UploadRefusesWithoutSettings: each missing setting is named and no process starts");

			string fakeUploader = Path.GetTempFileName();
			ContentUploader.Settings = () => ("https://example.test", token, fakeUploader);
			var lines = new System.Collections.Generic.List<string>();
			ContentUploader.RunProcess = (info, line) => { line("sending with " + token + " ok"); line("done"); return 0; };
			UploadResult redacted = ContentUploader.Upload("base", "1.17.2.1", null, "/tmp/base", lines.Add);
			Check(redacted.Ok && lines.Count == 2 && !string.Join("\n", lines).Contains(token) && lines[0].Contains("***"), "UploadLogRedactsToken: the log callback never sees the token (" + lines[0] + ")");

			ContentUploader.RunProcess = (info, line) => { line("upload failed: HTTP 401"); return 1; };
			UploadResult failed = ContentUploader.Upload("base", "1.17.2.1", null, "/tmp/base", s2 => { });
			Check(!failed.Ok && failed.Error.Contains("401"), "UploadFailureCarriesTheLastLine: " + failed.Error);
			File.Delete(fakeUploader);
		}
		finally
		{
			ContentUploader.Settings = savedSettings;
			ContentUploader.RunProcess = savedRun;
		}
	}

	// ---- Task 5 ----
	private static string MakeBase(string root, bool catalog = true, bool hash = true, bool state = true, string packs = null, bool bundle = true)
	{
		string folder = Path.Combine(root, "base-" + Guid.NewGuid().ToString("N").Substring(0, 6));
		Directory.CreateDirectory(folder);
		if (catalog) File.WriteAllText(Path.Combine(folder, "catalog_1.17.2.1.bin"), "c");
		if (hash) File.WriteAllText(Path.Combine(folder, "catalog_1.17.2.1.hash"), "h");
		if (state) File.WriteAllText(Path.Combine(folder, "content_state.bin"), "s");
		if (bundle) File.WriteAllText(Path.Combine(folder, "online-homescreen_assets_all_x.bundle"), "b");
		File.WriteAllText(Path.Combine(folder, "packs.json"), packs ?? "{\"contentVersion\":\"" + new string('a', 40) + "\",\"packs\":[{\"label\":\"pack:homescreen\",\"bytes\":12}]}");
		return folder;
	}

	private static void VerifyChecks()
	{
		string root = TempFolder();
		try
		{
			string log = Path.Combine(root, "Editor.log");
			File.WriteAllText(log, "old line\nAssets/X.cs(1,1): error CS0103: before the offset\n");
			long offset = new FileInfo(log).Length;
			Check(ShipVerify.LogErrors(log, offset) == null, "VerifyLogErrors: an error before the offset is not this build's");
			File.AppendAllText(log, "fine\nAssets/Y.cs(2,2): error CS0246: missing type\n");
			Check(ShipVerify.LogErrors(log, offset) != null && ShipVerify.LogErrors(log, offset).Contains("CS0246"), "VerifyLogErrors: a compile error after the offset is reported");
			File.WriteAllText(log, "start\nBuild failed: boom\n");
			Check(ShipVerify.LogErrors(log, 0) != null && ShipVerify.LogErrors(log, 0).Contains("Build failed"), "VerifyLogErrors: 'Build failed' is reported");
			Check(ShipVerify.LogErrors(Path.Combine(root, "missing.log"), 0) == null, "VerifyLogErrors: a missing log is not an error (it is reported as not scanned by the summary)");

			string player = Path.Combine(root, "single", "CPIsland.apk");
			Directory.CreateDirectory(Path.GetDirectoryName(player));
			Check(ShipVerify.PlayerError(player) != null, "VerifyPlayerMissingOrTiny: missing file");
			File.WriteAllBytes(player, new byte[100]);
			Check(ShipVerify.PlayerError(player) != null, "VerifyPlayerMissingOrTiny: a 100 byte file is not a player");
			File.WriteAllBytes(player, new byte[2 * 1024 * 1024]);
			Check(ShipVerify.PlayerError(player) == null, "VerifyPlayerMissingOrTiny: a 2 MB file passes");
			// Linux and Windows players: a tiny launcher next to the big files that hold the code.
			string folderPlayer = Path.Combine(root, "launcher", "CPIsland.x86_64");
			Directory.CreateDirectory(Path.GetDirectoryName(folderPlayer));
			File.WriteAllBytes(folderPlayer, new byte[4472]);
			Check(ShipVerify.PlayerError(folderPlayer) != null, "VerifyPlayerFolder: a launcher alone is not a player");
			File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(folderPlayer), "GameAssembly.so"), new byte[3 * 1024 * 1024]);
			Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(folderPlayer), "CPIsland_BackUpThisFolder_ButDontShipItWithYourGame"));
			File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(folderPlayer), "CPIsland_BackUpThisFolder_ButDontShipItWithYourGame", "symbols.bin"), new byte[5 * 1024 * 1024]);
			Check(ShipVerify.PlayerError(folderPlayer) == null, "VerifyPlayerFolder: a launcher with its big siblings passes");
			Check(ShipVerify.PlayerBytes(folderPlayer) == 4472 + 3 * 1024 * 1024, "VerifyPlayerFolder: the shippable size leaves out the BackUpThisFolder symbols (" + ShipVerify.PlayerBytes(folderPlayer) + ")");
			Check(ShipVerify.PlayerBytes(player) == 2 * 1024 * 1024, "VerifyPlayerFolder: a single-file player (apk) is its own size");

			Check(ShipVerify.BaseError(MakeBase(root)) == null, "VerifyBaseComplete: a complete base passes");
			Check((ShipVerify.BaseError(MakeBase(root, hash: false)) ?? "").Contains(".hash"), "VerifyBaseComplete: a missing catalog hash is named");
			Check((ShipVerify.BaseError(MakeBase(root, state: false)) ?? "").Contains("content_state.bin"), "VerifyBaseComplete: a missing content_state.bin is named");
			Check((ShipVerify.BaseError(MakeBase(root, catalog: false, hash: false)) ?? "").Contains("catalog"), "VerifyBaseComplete: a missing catalog is named");
			Check((ShipVerify.BaseError(MakeBase(root, bundle: false)) ?? "").Contains("bundle"), "VerifyBaseComplete: no bundles is named");
			Check((ShipVerify.BaseError(MakeBase(root, packs: "{\"contentVersion\":\"" + new string('a', 40) + "\",\"packs\":[{\"label\":\"pack:Bad Label\",\"bytes\":1}]}")) ?? "").Contains("pack:Bad Label"), "VerifyBaseComplete: a bad pack label is named");
			Check((ShipVerify.BaseError(MakeBase(root, packs: "not json")) ?? "").Contains("packs.json"), "VerifyBaseComplete: unreadable packs.json is named");

			ShipJob job = ShipJob.Create("online", new[] { "StandaloneLinux64", "Android" }, "/out", true, "1.17.2.1");
			job.Results.Add(new ShipJob.StepResult { Platform = "StandaloneLinux64", Ok = true, PlayerBytes = 1971L * 1048576, BaseBytes = 116L * 1048576, Seconds = 300 });
			job.Results.Add(new ShipJob.StepResult { Platform = "Android", Ok = false, Error = "module missing" });
			job.Failed = true;
			string summary = ShipVerify.Summary(job);
			ShipJob update = ShipJob.CreateUpdate("1.17.2.1", new[] { "StandaloneLinux64" }, "/out", "r1");
			update.Results.Add(new ShipJob.StepResult { Platform = "StandaloneLinux64", Ok = true, BaseBytes = 12L * 1048576, Seconds = 33 });
			update.UploadOk = true;
			string updateSummary = ShipVerify.Summary(update);
			Check(updateSummary.Contains("update 12 MB") && !updateSummary.Contains("player") && updateSummary.Contains("go live"), "SummaryUpdateShowsUpdateSize: " + updateSummary.Replace('\n', '|'));
			Check(summary.Contains("1971 MB") && summary.Contains("116 MB") && summary.Contains("FAILED") && summary.Contains("module missing") && summary.Contains("1.17.2.1"), "SummaryListsSizesAndFailures: " + summary.Replace('\n', '|'));

			// The upload runs once after the last platform, only for an online ship that asked for it and didn't fail.
			var savedRun = ContentUploader.RunProcess;
			var savedSettings = ContentUploader.Settings;
			string fakeUploader = Path.GetTempFileName();
			try
			{
				ContentUploader.Settings = () => ("https://example.test", "tok", fakeUploader);
				var runs = new System.Collections.Generic.List<string>();
				ContentUploader.RunProcess = (info, line) => { runs.Add(string.Join(" ", info.ArgumentList)); return 0; };
				ShipJob.ActiveTargetName = () => "StandaloneLinux64";
				ShipJob.SwitchTo = platform => false;
				ShipJob.BuildStep = (mode, platform, outDir) => new ShipJob.StepResult { Platform = platform, Ok = true };
				string savedPath = ShipJob.PathOverride;
				ShipJob.PathOverride = Path.Combine(root, "job.json");
				ShipJob up = ShipJob.Create("online", new[] { "StandaloneLinux64", "Android" }, "/out", true, "1.17.2.1");
				up.Advance();
				Check(runs.Count == 1 && runs[0].EndsWith("base 1.17.2.1 " + Path.Combine("/out", "base")) && up.UploadOk, "ShipUploadsBaseOnce: one base upload after the last platform (" + string.Join(";", runs) + ")");
				runs.Clear();
				ShipJob.BuildStep = (mode, platform, outDir) => new ShipJob.StepResult { Platform = platform, Ok = platform != "Android", Error = "x" };
				up = ShipJob.Create("online", new[] { "StandaloneLinux64", "Android" }, "/out", true, "1.17.2.1");
				up.Advance();
				Check(runs.Count == 0 && !up.UploadOk, "ShipDoesNotUploadOnFailure: a failed platform means nothing is uploaded");
				runs.Clear();
				ShipJob.BuildStep = (mode, platform, outDir) => new ShipJob.StepResult { Platform = platform, Ok = true };
				up = ShipJob.Create("offline", new[] { "StandaloneLinux64" }, "/out", true, "1.17.2");
				up.Advance();
				Check(runs.Count == 0, "ShipDoesNotUploadOffline: an offline ship has no base to upload");
				ShipJob.PathOverride = savedPath;
			}
			finally
			{
				ContentUploader.RunProcess = savedRun;
				ContentUploader.Settings = savedSettings;
				ShipJob.ResetInjection();
				File.Delete(fakeUploader);
			}
		}
		finally
		{
			ForceDelete(root);
		}
	}

	// ---- Task 6 ----
	private static void ShipRunnerChecks()
	{
		ShipArgs a = ShipArgs.Parse(new[] { "Unity", "-batchmode", "-mode", "online", "-platforms", "StandaloneLinux64,Android", "-out", "/o", "-upload", "-allow-dirty", "Packages/", "-allow-dirty", "Prefs" });
		Check(a.Mode == "online" && string.Join(",", a.Platforms) == "StandaloneLinux64,Android" && a.OutDir == "/o" && a.Upload && string.Join("|", a.AllowDirty) == "Packages/|Prefs", "ShipArgsParse: every flag is read");
		ShipArgs d = ShipArgs.Parse(new[] { "-mode", "offline", "-out", "/o" });
		Check(d.Platforms.Length == 1 && d.Platforms[0] == UnityEditor.EditorUserBuildSettings.activeBuildTarget.ToString() && !d.Upload, "ShipArgsParse: no -platforms means the active target only, no upload");
		Check(Throws(() => ShipArgs.Parse(new[] { "-out", "/o" })), "ShipArgsParse: missing -mode throws");
		Check(Throws(() => ShipArgs.Parse(new[] { "-mode", "online" })), "ShipArgsParse: missing -out throws");
		Check(Throws(() => ShipArgs.Parse(new[] { "-mode", "online", "-out", "/o", "-platforms", "PlayStation" })), "ShipArgsParse: an unknown platform throws");
		Check(Throws(() => ShipArgs.Parse(new[] { "-mode", "sideways", "-out", "/o" })), "ShipArgsParse: a bad mode throws");

		string repo = TempFolder();
		try
		{
			Action<string> git = args => { Process.Start(new ProcessStartInfo("git", "-C \"" + repo + "\" " + args) { UseShellExecute = false, RedirectStandardOutput = true }).WaitForExit(); };
			git("init -q"); git("config user.email t@t"); git("config user.name t");
			File.WriteAllText(Path.Combine(repo, "a.txt"), "1");
			git("add ."); git("commit -q -m init");
			FreshScene();
			ShipArgs ok = ShipArgs.Parse(new[] { "-mode", "offline", "-out", "/o" });
			Check(ShipRunner.Refusals(ok, repo, "1.17.2").Count == 0, "ShipRefusals: a clean tree and a fine version have none");
			File.WriteAllText(Path.Combine(repo, "a.txt"), "2");
			File.WriteAllText(Path.Combine(repo, "b.txt"), "new");
			string dirty = string.Join("|", ShipRunner.Refusals(ok, repo, "1.17.2"));
			Check(dirty.Contains("a.txt") && dirty.Contains("b.txt"), "ShipRefusals: uncommitted files are listed (" + dirty + ")");
			ShipArgs allow = ShipArgs.Parse(new[] { "-mode", "offline", "-out", "/o", "-allow-dirty", "a.txt", "-allow-dirty", "b.txt" });
			Check(ShipRunner.Refusals(allow, repo, "1.17.2").Count == 0, "ShipRefusals: -allow-dirty names exactly what may stay dirty");
			git("checkout -- a.txt"); File.Delete(Path.Combine(repo, "b.txt"));
			Check(ShipRunner.Refusals(ShipArgs.Parse(new[] { "-mode", "online", "-out", "/o" }), repo, "1.17.2").Any(r => r.Contains("4-part")), "ShipRefusals: a 3-part Online version is refused");
			Check(ShipRunner.Refusals(ShipArgs.Parse(new[] { "-mode", "offline", "-out", "/o", "-platforms", "StandaloneWindows64" }), repo, "1.17.2", new[] { "StandaloneLinux64" }).Any(r => r.Contains("StandaloneWindows64")), "ShipRefusals: a platform whose module isn't installed is refused");
			UnityEngine.GameObject dirtier = new UnityEngine.GameObject("dirty");
			UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
			Check(ShipRunner.Refusals(ok, repo, "1.17.2").Any(r => r.ToLower().Contains("scene")), "ShipRefusals: an unsaved scene is refused (a build would stall on Unity's Unsaved Scenes dialog)");
			FreshScene();
		}
		finally
		{
			ForceDelete(repo);
		}
	}

	// ---- Task 7 ----
	private static System.Collections.Generic.List<BaseInfo> Bases(string version, params string[] platforms)
	{
		return new System.Collections.Generic.List<BaseInfo> { new BaseInfo { clientVersion = version, platforms = platforms } };
	}

	private static void UpdateChecks()
	{
		UpdateArgs parsed = UpdateArgs.Parse(new[] { "Unity", "-batchmode", "-client-version", "1.17.2.1", "-platforms", "StandaloneLinux64,Android", "-id", "r9", "-out", "/o", "-allow-dirty", "Packages/" });
		Check(parsed.Version == "1.17.2.1" && string.Join(",", parsed.Platforms) == "StandaloneLinux64,Android" && parsed.ReleaseId == "r9" && parsed.OutDir == "/o" && parsed.AllowDirty.Count == 1, "UpdateArgsParse: every flag is read (-client-version, because Unity itself takes -version and exits)");
		UpdateArgs defaults = UpdateArgs.Parse(new[] { "-client-version", "1.17.2.1" });
		Check(defaults.ReleaseId.StartsWith("1.17.2.1-") && defaults.OutDir.Contains(defaults.ReleaseId) && defaults.Platforms.Length == 1, "UpdateArgsParse: release id and output folder default from the version");
		Check(Throws(() => UpdateArgs.Parse(new[] { "-version", "1.17.2.1" })), "UpdateArgsParse: -version alone is not accepted");
		Check(Throws(() => UpdateArgs.Parse(new string[0])), "UpdateArgsParse: a missing version throws");
		string repo = TempFolder();
		string root = TempFolder();
		string[] linux = { "StandaloneLinux64" };
		string[] installed = { "StandaloneLinux64", "Android" };
		try
		{
			Action<string> git = args => { Process.Start(new ProcessStartInfo("git", "-C \"" + repo + "\" " + args) { UseShellExecute = false, RedirectStandardOutput = true }).WaitForExit(); };
			git("init -q"); git("config user.email t@t"); git("config user.name t");
			File.WriteAllText(Path.Combine(repo, "a.txt"), "1");
			git("add ."); git("commit -q -m init");
			FreshScene();
			UpdateArgs ok = new UpdateArgs { Version = "1.17.2.1", Platforms = linux, ReleaseId = "r1", OutDir = "/o" };
			var goodBases = Bases("1.17.2.1", "StandaloneLinux64");
			Check(BuildContentUpdate.Refusals(ok, repo, "1.17.2.1", goodBases, installed).Count == 0, "UpdateRefusals: a matching version with a base and a clean tree has none");
			string mismatch = string.Join("|", BuildContentUpdate.Refusals(ok, repo, "1.17.2", goodBases, installed));
			Check(mismatch.Contains("1.17.2.1") && mismatch.Contains("This project is version 1.17.2 "), "UpdateRefusesVersionMismatch: names both versions (" + mismatch + ")");
			string noBase = string.Join("|", BuildContentUpdate.Refusals(ok, repo, "1.17.2.1", Bases("1.17.0.1", "StandaloneLinux64"), installed));
			Check(noBase.Contains("no base content"), "UpdateRefusesUnknownVersion: a version the server has no base for (" + noBase + ")");
			string noPlatform = string.Join("|", BuildContentUpdate.Refusals(new UpdateArgs { Version = "1.17.2.1", Platforms = new[] { "Android" }, ReleaseId = "r1", OutDir = "/o" }, repo, "1.17.2.1", goodBases, installed));
			Check(noPlatform.Contains("Android") && noPlatform.Contains("base"), "UpdateRefusesUnknownVersion: a platform the base doesn't have (" + noPlatform + ")");
			Check(BuildContentUpdate.Refusals(new UpdateArgs { Version = "1.17.2.1", Platforms = linux, ReleaseId = "bad id!", OutDir = "/o" }, repo, "1.17.2.1", goodBases, installed).Any(r => r.Contains("release id")), "UpdateRefusals: a release id the server would refuse");
			File.WriteAllText(Path.Combine(repo, "a.txt"), "2");
			Check(BuildContentUpdate.Refusals(ok, repo, "1.17.2.1", goodBases, installed).Any(r => r.Contains("a.txt")), "UpdateRefusesDirtyTree: uncommitted files are listed");
			git("checkout -- a.txt");

			// The build runs inside the state guard: whatever it does to the Addressables data is undone.
			string settingsAsset = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", ProjectStateGuard.AddressablesFolder, "AddressableAssetSettings.asset"));
			byte[] settingsBefore = File.ReadAllBytes(settingsAsset);
			var savedDownload = BuildContentUpdate.DownloadState;
			var savedBuilder = BuildContentUpdate.Builder;
			var savedUpload = ContentUploader.RunProcess;
			var savedSettings = ContentUploader.Settings;
			string savedPath = ShipJob.PathOverride;
			string fakeUploader = Path.GetTempFileName();
			try
			{
				ContentUploader.Settings = () => ("https://example.test", "tok", fakeUploader);
				var uploads = new System.Collections.Generic.List<string>();
				ContentUploader.RunProcess = (info, line) => { uploads.Add(string.Join(" ", info.ArgumentList)); return 0; };
				BuildContentUpdate.DownloadState = (version, platform, dest) => { File.WriteAllText(dest, "state"); return null; };
				ShipJob.PathOverride = Path.Combine(root, "job.json");
				ShipJob.ActiveTargetName = () => "StandaloneLinux64";
				ShipJob.SwitchTo = p => false;
				string outDir = Path.Combine(root, "out");
				string localPathSeen = null;
				BuildContentUpdate.Builder = (version, target, state) =>
				{
					var live = UnityEditor.AddressableAssets.AddressableAssetSettingsDefaultObject.GetSettings(true);
					localPathSeen = live.profileSettings.GetValueByName(live.activeProfileId, UnityEditor.AddressableAssets.Settings.AddressableAssetSettings.kLocalBuildPath);
					File.AppendAllText(settingsAsset, " ");
					string serverData = Path.Combine(root, "serverdata", target.ToString());
					Directory.CreateDirectory(serverData);
					File.WriteAllText(Path.Combine(serverData, "catalog_1.17.2.1.bin"), "c");
					File.WriteAllText(Path.Combine(serverData, "catalog_1.17.2.1.hash"), "h");
					File.WriteAllText(Path.Combine(serverData, "contentupdate_assets_all_x.bundle"), "b");
					return serverData;
				};
				var memory = UnityEditor.AddressableAssets.AddressableAssetSettingsDefaultObject.GetSettings(true);
				string localBefore = memory.profileSettings.GetValueByName(memory.activeProfileId, UnityEditor.AddressableAssets.Settings.AddressableAssetSettings.kLocalBuildPath);
				ShipJob job = ShipJob.CreateUpdate("1.17.2.1", linux, outDir, "r1");
				job.Advance();
				string localAfter = UnityEditor.AddressableAssets.AddressableAssetSettingsDefaultObject.GetSettings(true).profileSettings.GetValueByName(memory.activeProfileId, UnityEditor.AddressableAssets.Settings.AddressableAssetSettings.kLocalBuildPath);
				Check(localBefore == localAfter, "UpdateRestoresInMemorySettings: the in-memory profile is back to the committed value, so nothing saves the redirect later (" + localAfter + ")");
				Check(File.ReadAllBytes(settingsAsset).AsSpan().SequenceEqual(settingsBefore), "UpdateRestoresAddressablesData: the build's edits to the Addressables data are undone");
				Check(localPathSeen != null && localPathSeen.StartsWith(Path.GetTempPath().TrimEnd('/')) && localPathSeen.Contains("iceberg-update-local") && !Directory.Exists(localPathSeen), "UpdateRedirectsTheLocalBuildPath: donor bundles go to a temp folder (a committed Windows path would litter the project), removed afterwards (" + localPathSeen + ")");
				Check(File.Exists(Path.Combine(outDir, "update", "StandaloneLinux64", "contentupdate_assets_all_x.bundle")) && !job.Failed, "UpdateLaysOutOneFolderPerPlatform: <out>/update/<Platform>/ holds the update files");
				Check(File.Exists(Path.Combine(outDir, "update", "StandaloneLinux64", "packs.json")) && File.ReadAllText(Path.Combine(outDir, "update", "StandaloneLinux64", "parties.json")).Contains("\"holidayevent\""), "UpdateWritesPartiesJson: each update platform folder carries packs.json and parties.json");
				Check(uploads.Count == 1 && uploads[0].EndsWith("release 1.17.2.1 r1 " + Path.Combine(outDir, "update")) && job.UploadOk, "UpdateUploadsOneRelease: " + string.Join(";", uploads));

				uploads.Clear();
				BuildContentUpdate.Builder = (version, target, state) => null;
				job = ShipJob.CreateUpdate("1.17.2.1", linux, outDir, "r2");
				job.Advance();
				Check(uploads.Count == 0 && !job.Failed && job.Results.Count == 1 && job.Results[0].Skipped, "UpdateNothingChangedIsNotAnUpload: nothing to build means no upload and no failure");

				BuildContentUpdate.DownloadState = (version, platform, dest) => "the server has no content state";
				BuildContentUpdate.Builder = (version, target, state) => { throw new Exception("must not build without a state"); };
				job = ShipJob.CreateUpdate("1.17.2.1", linux, outDir, "r3");
				job.Advance();
				Check(job.Failed && job.Results[0].Error.Contains("content state") && uploads.Count == 0, "UpdateStateDownloadFailureStopsBeforeBuilding: " + job.Results[0].Error);
			}
			finally
			{
				BuildContentUpdate.DownloadState = savedDownload;
				BuildContentUpdate.Builder = savedBuilder;
				ContentUploader.RunProcess = savedUpload;
				ContentUploader.Settings = savedSettings;
				ShipJob.PathOverride = savedPath;
				ShipJob.ResetInjection();
				File.Delete(fakeUploader);
				File.WriteAllBytes(settingsAsset, settingsBefore);
			}
		}
		finally
		{
			ForceDelete(repo);
			ForceDelete(root);
		}
	}

	// Headless and CI runs have no Editor prefs worth touching: environment variables win over them and are never saved.
	private static void SettingsEnvChecks()
	{
		string[] names = { "ICEBERG_SERVER_URL", "ICEBERG_UPLOAD_TOKEN", "ICEBERG_UPLOADER" };
		string[] saved = names.Select(Environment.GetEnvironmentVariable).ToArray();
		string savedUrl = EditorPrefs.GetString("Iceberg.ServerUrl", "");
		try
		{
			EditorPrefs.SetString("Iceberg.ServerUrl", "https://prefs.example");
			Environment.SetEnvironmentVariable("ICEBERG_SERVER_URL", null);
			Check(IcebergSettings.ServerUrl == "https://prefs.example", "SettingsEnvOverridesPrefs: with no variable the prefs value is used");
			Environment.SetEnvironmentVariable("ICEBERG_SERVER_URL", "http://127.0.0.1:3055/");
			Environment.SetEnvironmentVariable("ICEBERG_UPLOAD_TOKEN", "icb_from_env");
			Environment.SetEnvironmentVariable("ICEBERG_UPLOADER", "/x/cdn-upload.ts");
			Check(IcebergSettings.ServerUrl == "http://127.0.0.1:3055" && IcebergSettings.Token == "icb_from_env" && IcebergSettings.UploaderPath == "/x/cdn-upload.ts", "SettingsEnvOverridesPrefs: the variables win over the prefs, a trailing slash is dropped");
			Check(EditorPrefs.GetString("Iceberg.ServerUrl", "") == "https://prefs.example", "SettingsEnvOverridesPrefs: reading the variables doesn't write the prefs");
		}
		finally
		{
			for (int i = 0; i < names.Length; i++) Environment.SetEnvironmentVariable(names[i], saved[i]);
			EditorPrefs.SetString("Iceberg.ServerUrl", savedUrl);
		}
	}

	// ---- Final review fixes ----
	private static void ReviewFixChecks()
	{
		string root = TempFolder();
		string savedPath = ShipJob.PathOverride;
		string[] two = { "StandaloneLinux64", "Android" };
		try
		{
			ShipJob.PathOverride = Path.Combine(root, "job.json");

			// 1. A job is resumed only by the editor session that started it: SessionState survives a script reload, not a restart.
			ShipJob.ActiveTargetName = () => "StandaloneLinux64";
			ShipJob.SwitchTo = platform => true;
			ShipJob.BuildStep = (mode, platform, outDir) => Ok(platform);
			ShipJob job = ShipJob.Create("offline", two, Path.Combine(root, "out"), false, "1.17.2");
			job.Advance();
			Check(ShipJob.TryResume() != null, "ResumeNeedsTheSameSession: a reload in the same session resumes");
			SessionState.EraseString("Iceberg.ShipJob");
			Check(ShipJob.TryResume() == null && File.Exists(ShipJob.JobPath + ".stale") && !File.Exists(ShipJob.JobPath), "ResumeNeedsTheSameSession: a job left by a killed session is renamed .stale, not resumed");
			ShipJob.ResetInjection();

			// 3. Whatever throws inside a run ends the job as failed; nothing escapes (a headless process would hang, a window stay locked).
			ShipJob.ActiveTargetName = () => "StandaloneLinux64";
			ShipJob.SwitchTo = platform => { throw new InvalidOperationException("no module"); };
			ShipJob.BuildStep = (mode, platform, outDir) => Ok(platform);
			job = ShipJob.Create("offline", two, Path.Combine(root, "out"), false, "1.17.2");
			bool threw = false;
			try { job.Advance(); } catch (Exception) { threw = true; }
			Check(!threw && job.Failed && job.Results.Any(r => !r.Ok && r.Error.Contains("no module")) && !File.Exists(ShipJob.JobPath), "AdvanceSurvivesExceptions: a failed target switch fails the job and removes the job file");
			var savedRun = ContentUploader.RunProcess;
			var savedSettings = ContentUploader.Settings;
			string fakeUploader = Path.GetTempFileName();
			try
			{
				ContentUploader.Settings = () => ("https://example.test", "tok", fakeUploader);
				ContentUploader.RunProcess = (info, line) => { throw new System.ComponentModel.Win32Exception("bun not found"); };
				ShipJob.SwitchTo = platform => false;
				ShipJob.ActiveTargetName = () => "StandaloneLinux64";
				job = ShipJob.Create("online", new[] { "StandaloneLinux64" }, Path.Combine(root, "out"), true, "1.17.2.1");
				threw = false;
				try { job.Advance(); } catch (Exception) { threw = true; }
				Check(!threw && !job.UploadOk && (job.UploadError ?? "").Contains("bun not found") && !File.Exists(ShipJob.JobPath), "AdvanceSurvivesExceptions: an uploader that can't start is a recorded upload failure, not a crash");

				// 4. The upload folder holds only this run's platforms.
				string outDir = Path.Combine(root, "out2");
				Directory.CreateDirectory(Path.Combine(outDir, "base", "Android"));
				File.WriteAllText(Path.Combine(outDir, "base", "Android", "old.bundle"), "stale");
				Directory.CreateDirectory(Path.Combine(outDir, "update", "Android"));
				File.WriteAllText(Path.Combine(outDir, "update", "Android", "old.bundle"), "stale");
				ContentUploader.RunProcess = (info, line) => 0;
				job = ShipJob.Create("online", new[] { "StandaloneLinux64" }, outDir, true, "1.17.2.1");
				job.Advance();
				Check(!Directory.Exists(Path.Combine(outDir, "base", "Android")) && !Directory.Exists(Path.Combine(outDir, "update", "Android")), "UploadFolderHoldsOnlyThisRun: a platform folder left by an earlier run is cleared before the first step");
			}
			finally
			{
				ContentUploader.RunProcess = savedRun;
				ContentUploader.Settings = savedSettings;
				File.Delete(fakeUploader);
				ShipJob.ResetInjection();
			}

			// 5. Each platform's player has its own folder (Linux and Windows both have a CPIsland_Data).
			string linuxPlayer = IcebergBuild.PlayerPath("/o", UnityEditor.BuildTarget.StandaloneLinux64);
			string windowsPlayer = IcebergBuild.PlayerPath("/o", UnityEditor.BuildTarget.StandaloneWindows64);
			Check(linuxPlayer == Path.Combine("/o", "player", "StandaloneLinux64", "CPIsland.x86_64") && Path.GetDirectoryName(linuxPlayer) != Path.GetDirectoryName(windowsPlayer), "PlayerPathPerPlatform: " + linuxPlayer + " vs " + windowsPlayer);

			// 7. The tree check fails closed.
			string notRepo = Path.Combine(root, "plain");
			Directory.CreateDirectory(notRepo);
			Check(Throws(() => ShipPreflight.DirtyFiles(notRepo)), "PreflightFailsClosed: a folder git can't read is an error, not a clean tree");
			string repo = Path.Combine(root, "repo");
			Directory.CreateDirectory(repo);
			Action<string> git = args => { Process.Start(new ProcessStartInfo("git", "-C \"" + repo + "\" " + args) { UseShellExecute = false, RedirectStandardOutput = true }).WaitForExit(); };
			git("init -q"); git("config user.email t@t"); git("config user.name t"); git("config status.showUntrackedFiles no");
			File.WriteAllText(Path.Combine(repo, "a.txt"), "1");
			git("add ."); git("commit -q -m init");
			File.WriteAllText(Path.Combine(repo, "new.txt"), "x");
			Check(string.Join("|", ShipPreflight.DirtyFiles(repo)).Contains("new.txt"), "PreflightFailsClosed: untracked files count even when the user's git config hides them");

			// Output folder and server URL sanity.
			var args1 = ShipArgs.Parse(new[] { "-mode", "offline", "-out", "relative/dir" });
			Check(ShipRunner.Refusals(args1, repo, "1.17.2", new[] { "StandaloneLinux64" }).Any(r => r.Contains("output folder")), "OutputFolderMustBeAbsoluteAndOutsideTheProject: a relative folder is refused");
			var args2 = ShipArgs.Parse(new[] { "-mode", "offline", "-out", Path.Combine(UnityEngine.Application.dataPath, "..", "out") });
			Check(ShipRunner.Refusals(args2, repo, "1.17.2", new[] { "StandaloneLinux64" }).Any(r => r.Contains("output folder")), "OutputFolderMustBeAbsoluteAndOutsideTheProject: a folder inside the Unity project is refused");
			Check(ContentUploader.UrlError("https://iceberg.example") == null && ContentUploader.UrlError("http://127.0.0.1:3055") == null && ContentUploader.UrlError("http://localhost:3055") == null, "ServerUrlIsHttpsOrLocal: https and local http are fine");
			Check(ContentUploader.UrlError("http://iceberg.example") != null && ContentUploader.UrlError("ftp://x") != null && ContentUploader.UrlError("not a url") != null, "ServerUrlIsHttpsOrLocal: plain http to another host (it would send the token in the clear) and junk are refused");
		}
		finally
		{
			ShipJob.PathOverride = savedPath;
			ShipJob.ResetInjection();
			ForceDelete(root);
		}
	}

	// The party catalog: the seeded asset is valid for this project, each way the server would drop an entry is refused at
	// ship, and parties.json carries the catalog.
	private static void PartyCatalogChecks()
	{
		PartyCatalog asset = PartyCatalog.Load();
		Check(asset != null && asset.parties.Length > 0, "PartyCatalog: the seeded asset exists");
		if (asset == null) return;
		HashSet<string> labels = PartiesJson.ProjectPackLabels();
		Func<int, string, bool> exists = PartiesJson.DateAssetInProject;
		List<string> errors = PartiesJson.Validate(asset, labels, exists);
		PartyEntry holidayDefault = asset.parties.FirstOrDefault(p => p.id == 0);
		PartyEntry holidayParty = asset.parties.FirstOrDefault(p => p.id == 45);
		Check(holidayDefault != null && holidayParty != null && holidayDefault.inRotation && !holidayParty.inRotation && holidayDefault.defaultStart == "11-30" && asset.parties.All(p => p.id != 35), "PartyCatalog: Holiday 2017 (0) is the default Holiday from Nov 30 with Construction as a phase; Holiday Party 2026 (45) is out of rotation");
		Check(errors.Count == 0, "PartyCatalog: catalog valid (" + string.Join("; ", errors) + ")");

		Func<PartyCatalog> copy = () =>
		{
			PartyCatalog c = UnityEngine.ScriptableObject.CreateInstance<PartyCatalog>();
			UnityEngine.JsonUtility.FromJsonOverwrite(UnityEngine.JsonUtility.ToJson(asset), c);
			return c;
		};
		errors = PartiesJson.Validate(asset, labels, (id, name) => id != 36 && exists(id, name));
		Check(errors.Any(e => e.Contains("36") && e.Contains("no date asset")), "PartyCatalog: a missing date asset is refused");
		errors = PartiesJson.Validate(asset, labels, (id, name) => id != 37 && exists(id, name));
		Check(errors.Any(e => e.Contains("phase 37") && e.Contains("no date asset")), "PartyCatalog: a phase without its date asset is refused");
		PartyCatalog bad = copy();
		bad.parties[1].packs = new[] { "pack:nosuchpack" };
		Check(PartiesJson.Validate(bad, labels, exists).Any(e => e.Contains("unknown pack pack:nosuchpack")), "PartyCatalog: an unknown pack is refused");
		bad = copy();
		bad.parties[2].id = bad.parties[1].id;
		Check(PartiesJson.Validate(bad, labels, exists).Any(e => e.Contains("duplicate id")), "PartyCatalog: a duplicate id is refused");
		bad = copy();
		bad.parties[0].phases[0].id = bad.parties[1].id;
		Check(PartiesJson.Validate(bad, labels, exists).Any(e => e.Contains("id already used") || e.Contains("duplicate id")), "PartyCatalog: a phase reusing a party id is refused");
		bad = copy();
		bad.parties[1].defaultStart = "13-40";
		Check(PartiesJson.Validate(bad, labels, exists).Any(e => e.Contains("bad start date")), "PartyCatalog: a bad date is refused");

		string version = new string('b', 40);
		string json = PartiesJson.Build(version, asset);
		PartyCatalog parsed = UnityEngine.ScriptableObject.CreateInstance<PartyCatalog>();
		PartiesFileProbe probe = UnityEngine.JsonUtility.FromJson<PartiesFileProbe>(json);
		PartyEntry holiday = probe.parties.FirstOrDefault(p => p.id == 0);
		PartyEntry h2017 = probe.parties.FirstOrDefault(p => p.id == 34);
		Check(probe.version == 1 && probe.contentVersion == version, "PartyCatalog: parties.json has version 1 and the content version");
		Check(holiday != null && holiday.name == "holidayevent" && string.Join(",", holiday.phases.Select(p => p.id)) == "35,36,37,38,39", "PartyCatalog: parties.json round-trip: Holiday with phases 35..39");
		Check(h2017 != null && h2017.name == "halloween2017" && string.Join(",", h2017.phases.Select(p => p.id)) == "51,52,53", "PartyCatalog: parties.json round-trip: Halloween 2017 with phases 51..53");
		Check(json.Contains("\"inRotation\":false") && json.Contains("\"defaultStart\":\"12-01\""), "PartyCatalog: parties.json carries inRotation and the default dates");
		Check(Throws(() => PartiesJson.Build("nothex", asset)), "PartyCatalog: a bad content version is refused");
	}

	[Serializable]
	private class PartiesFileProbe
	{
		public int version;
		public string contentVersion;
		public PartyEntry[] parties;
	}
}
