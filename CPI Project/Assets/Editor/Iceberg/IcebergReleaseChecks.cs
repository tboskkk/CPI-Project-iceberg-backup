using System;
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
		try
		{
			GuardChecks();
			GeneratorLeavesTreeClean();
			PreflightDirty();
			PreflightVersion();
			ZeroDiffTwoRuns();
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
}
