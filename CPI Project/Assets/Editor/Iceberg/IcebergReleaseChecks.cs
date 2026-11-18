using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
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
}
