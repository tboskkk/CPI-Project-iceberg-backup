using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class UpdateArgs
{
	public string Version;
	public string[] Platforms;
	public string ReleaseId;
	public string OutDir;
	public List<string> AllowDirty = new List<string>();

	//   Unity -batchmode -nographics -buildTarget <Platform> -projectPath <proj> -executeMethod IcebergBuild.ContentUpdateFromArgs
	//         -client-version 1.17.2.1 [-platforms StandaloneLinux64,Android] [-id <release id>] [-out <folder>] [-allow-dirty <substring>]...
	public static UpdateArgs Parse(string[] args)
	{
		UpdateArgs parsed = new UpdateArgs();
		string platforms = null;
		for (int i = 0; i < args.Length; i++)
		{
			string next = i + 1 < args.Length ? args[i + 1] : null;
			switch (args[i])
			{
			case "-client-version": parsed.Version = next; break;
			case "-platforms": platforms = next; break;
			case "-id": parsed.ReleaseId = next; break;
			case "-out": parsed.OutDir = next; break;
			case "-allow-dirty":
				if (next != null) parsed.AllowDirty.Add(next);
				break;
			}
		}
		if (string.IsNullOrEmpty(parsed.Version))
		{
			throw new ArgumentException("-client-version <client version> is required");
		}
		parsed.Platforms = platforms == null ? new[] { EditorUserBuildSettings.activeBuildTarget.ToString() } : platforms.Split(',').Select(p => p.Trim()).Where(p => p.Length > 0).ToArray();
		if (string.IsNullOrEmpty(parsed.ReleaseId))
		{
			parsed.ReleaseId = BuildContentUpdate.DefaultReleaseId(parsed.Version);
		}
		if (string.IsNullOrEmpty(parsed.OutDir))
		{
			parsed.OutDir = BuildContentUpdate.DefaultOutDir(parsed.ReleaseId);
		}
		return parsed;
	}
}

// Iceberg/Build Content Update: a content update against a shipped client's base, uploaded as a ready (not live) release.
// The build runs inside a ProjectStateGuard, so the temporary "Content Update" group and label changes it makes to the
// Addressables data are undone, and the local build path is redirected to a temp folder (see BuildOne).
public static class BuildContentUpdate
{
	private static readonly Regex releaseId = new Regex("^[A-Za-z0-9][A-Za-z0-9._-]{0,39}$");

	// ---- seams the checks replace ----
	// (version, platform, destFile) -> null on success, else the error
	internal static Func<string, string, string, string> DownloadState = ContentUploader.DownloadState;
	// (version, target, statePath) -> the folder holding the update, or null when nothing changed
	internal static Func<string, BuildTarget, string, string> Builder = GenerateCdnUpdate.BuildUpdateFolder;

	public static string DefaultReleaseId(string version)
	{
		return version + "-" + DateTime.Now.ToString("yyyyMMdd-HHmm");
	}

	public static string DefaultOutDir(string id)
	{
		return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "src", "CPI-Update-" + id);
	}

	public static List<string> Refusals(UpdateArgs args, string repoRoot, string projectVersion, List<BaseInfo> bases, string[] installed)
	{
		List<string> refusals = new List<string>();
		if (args.Version != projectVersion)
		{
			refusals.Add("This project is version " + projectVersion + " but the update is for client " + args.Version + ": check out the shipped client's version first.");
		}
		if (args.ReleaseId == null || !releaseId.IsMatch(args.ReleaseId))
		{
			refusals.Add("The release id '" + args.ReleaseId + "' is not allowed (letters, digits, . _ -, at most 40).");
		}
		BaseInfo baseInfo = bases.FirstOrDefault(b => b.clientVersion == args.Version);
		if (baseInfo == null)
		{
			refusals.Add("The server has no base content for client " + args.Version + " (it has: " + (bases.Count == 0 ? "none" : string.Join(", ", bases.Select(b => b.clientVersion))) + ").");
		}
		foreach (string platform in args.Platforms)
		{
			if (baseInfo != null && !(baseInfo.platforms ?? new string[0]).Contains(platform))
			{
				refusals.Add("The base for " + args.Version + " has no " + platform + " content.");
			}
			if (!installed.Contains(platform))
			{
				refusals.Add("The Unity module for " + platform + " is not installed.");
			}
		}
		string outputError = ShipRunner.OutputFolderError(args.OutDir);
		if (outputError != null)
		{
			refusals.Add(outputError);
		}
		foreach (string error in PartiesJson.ProjectErrors())
		{
			refusals.Add("Party catalog: " + error);
		}
		foreach (string line in ShipPreflight.DirtyFiles(repoRoot))
		{
			if (!args.AllowDirty.Any(allowed => line.Contains(allowed)))
			{
				refusals.Add("Uncommitted: " + line);
			}
		}
		for (int i = 0; i < SceneManager.sceneCount; i++)
		{
			if (SceneManager.GetSceneAt(i).isDirty)
			{
				refusals.Add("Unsaved scene '" + SceneManager.GetSceneAt(i).name + "': save or close it (a build would stop on Unity's Unsaved Scenes dialog).");
			}
		}
		return refusals;
	}

	// Throws with every refusal (including a server that can't be reached), else starts the job.
	public static ShipJob Begin(UpdateArgs args, bool headless = false)
	{
		AssetDatabase.SaveAssets();
		List<BaseInfo> bases = ContentUploader.ListBases();
		List<string> refusals = Refusals(args, ShipRunner.RepoRoot(), PlayerSettings.bundleVersion, bases, ShipJob.InstalledPlatforms());
		if (refusals.Count > 0)
		{
			throw new InvalidOperationException(string.Join("\n", refusals));
		}
		ShipJob job = ShipJob.CreateUpdate(args.Version, args.Platforms, args.OutDir, args.ReleaseId);
		job.Headless = headless;
		job.Save();
		job.Advance();
		return job;
	}

	// One platform: fetch the base's content state, build against it (state guard around it), lay the files out under
	// <out>/update/<Platform>/. Always returns a result; failures are in it.
	internal static ShipJob.StepResult BuildOne(ShipJob job, string platform)
	{
		DateTime started = DateTime.UtcNow;
		ShipJob.StepResult result = new ShipJob.StepResult { Platform = platform };
		string statePath = Path.Combine(Path.GetTempPath(), "iceberg-state-" + Guid.NewGuid().ToString("N") + ".bin");
		try
		{
			string error = DownloadState(job.Version, platform, statePath);
			if (error != null)
			{
				throw new InvalidOperationException("Could not get the base's content state: " + error);
			}
			string folder;
			// The update build also writes the unchanged "donor" bundles to the local build path. The committed profile holds a
			// Windows path (G:/...), which on Linux becomes a junk folder inside the project: send them to a temp folder instead.
			string localBuild = Path.Combine(Path.GetTempPath(), "iceberg-update-local-" + Guid.NewGuid().ToString("N"));
			try
			{
				using (ProjectStateGuard.Snapshot())
				{
					AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.GetSettings(true);
					settings.profileSettings.SetValue(settings.activeProfileId, AddressableAssetSettings.kLocalBuildPath, localBuild);
					folder = Builder(job.Version, IcebergBuild.ParseTarget(platform), statePath);
				}
			}
			finally
			{
				if (Directory.Exists(localBuild))
				{
					Directory.Delete(localBuild, true);
				}
			}
			if (folder == null)
			{
				result.Skipped = true;
			}
			else
			{
				string problem = ReleaseFolderError(folder);
				if (problem != null)
				{
					throw new InvalidOperationException(problem);
				}
				string destination = Path.Combine(job.OutDir, "update", platform);
				if (Directory.Exists(destination))
				{
					Directory.Delete(destination, true);
				}
				Directory.CreateDirectory(destination);
				foreach (string file in Directory.GetFiles(folder))
				{
					File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
				}
				string contentVersion = File.ReadAllText(Path.Combine(Application.dataPath, "Game", "Resources", "Configuration", "ContentVersion.txt")).Trim();
				IcebergBuild.WritePackMetadata(destination, contentVersion, false);
				result.BaseBytes = ShipVerify.FolderBytes(destination);
			}
			result.Ok = true;
		}
		catch (Exception e)
		{
			result.Error = e.Message;
		}
		finally
		{
			File.Delete(statePath);
		}
		result.Seconds = (DateTime.UtcNow - started).TotalSeconds;
		return result;
	}

	// A release folder as the server takes it: exactly one catalog with its hash, and at least one bundle.
	public static string ReleaseFolderError(string folder)
	{
		string[] catalogs = Directory.GetFiles(folder, "catalog_*.bin");
		if (catalogs.Length != 1 || !File.Exists(Path.ChangeExtension(catalogs[0], ".hash")))
		{
			return "Expected exactly one catalog_*.bin with its .hash in " + folder + ", found " + catalogs.Length + ".";
		}
		return Directory.GetFiles(folder, "*.bundle").Length == 0 ? "The update has no bundle files." : null;
	}
}

public sealed class BuildContentUpdateWindow : EditorWindow
{
	private System.Collections.Generic.List<BaseInfo> bases = new System.Collections.Generic.List<BaseInfo>();
	private int versionIndex;
	private string[] installed;
	private bool[] selected;
	private string releaseId = "";
	private string message = "";
	private string[] refusals = new string[0];

	[MenuItem("Iceberg/Build Content Update")]
	private static void Open()
	{
		GetWindow<BuildContentUpdateWindow>("Build Content Update").Show();
	}

	private void OnEnable()
	{
		installed = ShipJob.InstalledPlatforms();
		selected = installed.Select(p => p == EditorUserBuildSettings.activeBuildTarget.ToString()).ToArray();
		Reload();
	}

	private void Reload()
	{
		try
		{
			bases = ContentUploader.ListBases();
			message = bases.Count == 0 ? "The server has no base content yet." : "";
			int project = bases.FindIndex(b => b.clientVersion == PlayerSettings.bundleVersion);
			versionIndex = Math.Max(0, project);
			releaseId = BuildContentUpdate.DefaultReleaseId(bases.Count > 0 ? bases[versionIndex].clientVersion : PlayerSettings.bundleVersion);
		}
		catch (Exception e)
		{
			bases = new System.Collections.Generic.List<BaseInfo>();
			message = e.Message;
		}
	}

	private void OnGUI()
	{
		bool running = File.Exists(ShipJob.JobPath);
		if (GUILayout.Button("Refresh versions from the server"))
		{
			Reload();
		}
		if (message.Length > 0)
		{
			EditorGUILayout.HelpBox(message, MessageType.Warning);
		}
		EditorGUILayout.LabelField("This project is version", PlayerSettings.bundleVersion);
		using (new EditorGUI.DisabledScope(running || bases.Count == 0))
		{
			versionIndex = EditorGUILayout.Popup("Client version", versionIndex, bases.Select(b => b.clientVersion).ToArray());
			for (int i = 0; i < installed.Length; i++)
			{
				selected[i] = EditorGUILayout.ToggleLeft(installed[i], selected[i]);
			}
			releaseId = EditorGUILayout.TextField("Release id", releaseId);
			if (GUILayout.Button("Build and upload (lands as ready, not live)"))
			{
				Start();
			}
		}
		foreach (string refusal in refusals)
		{
			EditorGUILayout.HelpBox(refusal, MessageType.Error);
		}
	}

	private void Start()
	{
		UpdateArgs args = new UpdateArgs { Version = bases[versionIndex].clientVersion, Platforms = installed.Where((p, i) => selected[i]).ToArray(), ReleaseId = releaseId };
		args.OutDir = BuildContentUpdate.DefaultOutDir(args.ReleaseId);
		refusals = new[] { "Started: progress shows in the Console." };
		EditorApplication.delayCall += () =>
		{
			try
			{
				BuildContentUpdate.Begin(args);
			}
			catch (Exception e)
			{
				refusals = e.Message.Split('\n');
			}
			Repaint();
		};
	}
}
