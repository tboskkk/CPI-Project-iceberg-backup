using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// A multi-platform ship, persisted so it survives the script reload that switching the build target causes.
// The job file lives in Library/ (never committed). It holds no token: uploads read the token from EditorPrefs when they run.
// Advance() builds the platforms in order; before a platform whose target isn't active it saves the job and switches,
// and the resume hook at the bottom of this file continues it after the reload.
public sealed class ShipJob
{
	[Serializable]
	public sealed class StepResult
	{
		public string Platform;
		public bool Ok;
		public string Error;
		public long PlayerBytes;
		public long BaseBytes;
		public double Seconds;
		// A content update with nothing changed: not a failure, nothing to upload.
		public bool Skipped;
	}

	public const double StaleHours = 6;

	public string Kind = "ship";
	public string Mode;
	public string[] Platforms;
	public string OutDir;
	public bool Upload;
	public string ServerUrl;
	public bool DebugMenu;
	// Picked once per job: every platform it builds carries this content version, so their bases upload as one.
	public string ContentVersion;
	public string Version;
	public string StartedUtc;
	public int Index;
	public bool Failed;
	public bool Headless;
	public string ReleaseId;
	public bool UploadOk;
	public string UploadError;
	public List<StepResult> Results = new List<StepResult>();

	// ---- seams the checks replace ----
	internal static string PathOverride;
	internal static Func<string> ActiveTargetName = () => EditorUserBuildSettings.activeBuildTarget.ToString();
	// Starts a switch to the platform's build target; true when a script reload follows (the job then resumes after it).
	internal static Func<string, bool> SwitchTo = SwitchToTarget;
	internal static Func<string, string, string, StepResult> BuildStep = BuildPlatform;
	internal static Func<ShipJob, string, StepResult> UpdateStep = BuildContentUpdate.BuildOne;

	internal static void ResetInjection()
	{
		ActiveTargetName = () => EditorUserBuildSettings.activeBuildTarget.ToString();
		SwitchTo = SwitchToTarget;
		BuildStep = BuildPlatform;
		UpdateStep = BuildContentUpdate.BuildOne;
	}

	public static string JobPath
	{
		get { return PathOverride ?? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Library", "IcebergShipJob.json")); }
	}

	public static ShipJob Create(string mode, string[] platforms, string outDir, bool upload, string version)
	{
		string started = DateTime.UtcNow.ToString("o");
		return new ShipJob { Mode = mode, Platforms = platforms, OutDir = outDir, Upload = upload, Version = version, StartedUtc = started, ContentVersion = GenerateManifest.ShipContentVersion(version, started) };
	}

	// Refuses (throws, writes nothing) when the version doesn't fit the mode; the git and scene checks live in the window and twin.
	public static ShipJob Start(string mode, string[] platforms, string outDir, bool upload, bool headless = false, string serverUrl = null, bool debugMenu = false)
	{
		string error = ShipPreflight.VersionError(PlayerSettings.bundleVersion, mode);
		if (error != null)
		{
			throw new InvalidOperationException(error);
		}
		ShipJob job = Create(mode, platforms, outDir, upload, PlayerSettings.bundleVersion);
		job.Headless = headless;
		job.ServerUrl = serverUrl;
		job.DebugMenu = debugMenu;
		job.Save();
		job.Advance();
		return job;
	}

	public static ShipJob CreateUpdate(string version, string[] platforms, string outDir, string releaseId)
	{
		ShipJob job = Create("update", platforms, outDir, true, version);
		job.ReleaseId = releaseId;
		return job;
	}

	public static string[] InstalledPlatforms()
	{
		var all = new[] { ("StandaloneLinux64", BuildTargetGroup.Standalone, BuildTarget.StandaloneLinux64), ("StandaloneWindows64", BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64), ("Android", BuildTargetGroup.Android, BuildTarget.Android) };
		return all.Where(p => BuildPipeline.IsBuildTargetSupported(p.Item2, p.Item3)).Select(p => p.Item1).ToArray();
	}

	// SessionState survives a script reload but not an editor restart: only the session that started a job may resume it.
	private const string SessionKey = "Iceberg.ShipJob";

	public void Save()
	{
		Directory.CreateDirectory(Path.GetDirectoryName(JobPath));
		File.WriteAllText(JobPath, JsonUtility.ToJson(this, true));
		SessionState.SetString(SessionKey, StartedUtc ?? "");
	}

	public static ShipJob Load()
	{
		return File.Exists(JobPath) ? JsonUtility.FromJson<ShipJob>(File.ReadAllText(JobPath)) : null;
	}

	// The job to resume after a reload, or null. A job older than StaleHours is a dead run: it is renamed .stale, never resumed.
	public static ShipJob TryResume()
	{
		ShipJob job = Load();
		if (job == null)
		{
			return null;
		}
		DateTime started;
		bool sameSession = SessionState.GetString(SessionKey, "") == job.StartedUtc;
		if (!sameSession || !DateTime.TryParse(job.StartedUtc, null, System.Globalization.DateTimeStyles.RoundtripKind, out started) || (DateTime.UtcNow - started).TotalHours > StaleHours)
		{
			File.Copy(JobPath, JobPath + ".stale", true);
			File.Delete(JobPath);
			Debug.LogWarning("Iceberg: a ship job from an earlier or interrupted run was found and dropped (" + JobPath + ".stale). Check 'git status': an interrupted build can leave Addressables files modified.");
			return null;
		}
		return job;
	}

	// Builds the remaining platforms. Returns when done, failed, or when a target switch has started a reload.
	public void Advance()
	{
		try
		{
			AdvanceSteps();
		}
		catch (Exception e)
		{
			// Nothing may escape: a headless process would hang without its exit, a window would stay locked on a dead job.
			Failed = true;
			Results.Add(new StepResult { Platform = Index < Platforms.Length ? Platforms[Index] : "(finishing)", Error = e.Message });
			Debug.LogException(e);
		}
		Finish();
	}

	private void AdvanceSteps()
	{
		if (Index == 0 && Results.Count == 0)
		{
			// The upload takes whole <out>/base and <out>/update folders: nothing from an earlier run may ride along.
			foreach (string stale in new[] { "base", "update" })
			{
				string folder = Path.Combine(OutDir, stale);
				if (Directory.Exists(folder))
				{
					Directory.Delete(folder, true);
				}
			}
		}
		while (Index < Platforms.Length)
		{
			string platform = Platforms[Index];
			if (ActiveTargetName() != platform)
			{
				Save();
				if (SwitchTo(platform))
				{
					reloadPending = true;
					return;
				}
			}
			StepResult result = Mode == "update" ? UpdateStep(this, platform) : BuildStep(Mode, platform, OutDir);
			Results.Add(result);
			Index++;
			if (!result.Ok)
			{
				Failed = true;
				break;
			}
			Save();
		}
		if (!Failed && Upload && Mode == "online")
		{
			UploadBase();
		}
		else if (!Failed && Mode == "update" && Results.Any(r => !r.Skipped))
		{
			UploadRelease();
		}
	}

	[NonSerialized]
	private bool reloadPending;

	// A content update: one release upload for every platform's update folder; it lands ready, not live.
	private void UploadRelease()
	{
		RunUpload("release", ReleaseId, "update");
	}

	// One upload for every platform's base, after the last platform built.
	private void UploadBase()
	{
		RunUpload("base", null, "base");
	}

	private void RunUpload(string kind, string releaseId, string folder)
	{
		try
		{
			UploadResult result = ContentUploader.Upload(kind, Version, releaseId, Path.Combine(OutDir, folder), line => Debug.Log("Iceberg upload: " + line));
			UploadOk = result.Ok;
			UploadError = result.Error;
		}
		catch (Exception e)
		{
			UploadOk = false;
			UploadError = e.Message;
		}
	}

	private void Finish()
	{
		if (reloadPending)
		{
			return;
		}
		if (File.Exists(JobPath))
		{
			File.Copy(JobPath, JobPath + ".last", true);
			File.Delete(JobPath);
		}
		string summary = ShipVerify.Summary(this);
		if (Failed || (Upload && !UploadOk && Mode == "online") || (Mode == "update" && Results.Any(r => !r.Skipped) && !UploadOk))
		{
			Debug.LogError(summary);
		}
		else
		{
			Debug.Log(summary);
		}
		// A headless run ends with the job (which may have been resumed after a platform switch): exit 0 only if everything worked.
		if (Headless && Application.isBatchMode)
		{
			EditorApplication.Exit(Failed || (Upload && Mode == "online" && !UploadOk) || (Mode == "update" && Results.Any(r => !r.Skipped) && !UploadOk) ? 1 : 0);
		}
	}

	private static bool SwitchToTarget(string platform)
	{
		BuildTarget target = IcebergBuild.ParseTarget(platform);
		if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildPipeline.GetBuildTargetGroup(target), target))
		{
			throw new InvalidOperationException("Could not switch the editor to " + platform + " (is its Unity module installed?).");
		}
		return true;
	}

	// BuildStep keeps its three-argument shape (checks fake it); the server URL and debug-menu flag come from the saved job,
	// which Start writes before the first step and which survives the build-target switch.
	private static StepResult BuildPlatform(string mode, string platform, string outDir)
	{
		ShipJob job = Load();
		return BuildPlatform(mode, platform, outDir, job != null ? job.ServerUrl : null, job != null && job.DebugMenu, job != null ? job.ContentVersion : null);
	}

	private static StepResult BuildPlatform(string mode, string platform, string outDir, string serverUrl, bool debugMenu, string contentVersion)
	{
		DateTime started = DateTime.UtcNow;
		StepResult result = new StepResult { Platform = platform };
		try
		{
			string log = ShipVerify.EditorLogPath();
			long logOffset = ShipVerify.LogLength(log);
			IcebergBuild.BuildPlayer(mode, platform, outDir, serverUrl, debugMenu, contentVersion);
			string player = IcebergBuild.PlayerPath(outDir, IcebergBuild.ParseTarget(platform));
			string problem = ShipVerify.PlayerError(player) ?? ShipVerify.LogErrors(log, logOffset);
			if (problem == null && mode == "online")
			{
				string baseFolder = Path.Combine(outDir, "base", platform);
				problem = ShipVerify.BaseError(baseFolder);
				result.BaseBytes = ShipVerify.FolderBytes(baseFolder);
			}
			if (problem != null)
			{
				throw new InvalidOperationException(problem);
			}
			result.PlayerBytes = ShipVerify.PlayerBytes(player);
			result.Ok = true;
		}
		catch (Exception e)
		{
			result.Error = e.Message;
		}
		result.Seconds = (DateTime.UtcNow - started).TotalSeconds;
		return result;
	}
}

[InitializeOnLoad]
internal static class ShipJobResume
{
	static ShipJobResume()
	{
		// Not delayCall: it can be starved after a reload; update fires on the first editor tick and unsubscribes itself.
		EditorApplication.CallbackFunction resume = null;
		resume = () =>
		{
			EditorApplication.update -= resume;
			ShipJob job = ShipJob.TryResume();
			if (job != null)
			{
				Debug.Log("Iceberg: resuming the ship job at platform " + job.Index + " of " + job.Platforms.Length);
				job.Advance();
			}
		};
		EditorApplication.update += resume;
	}
}
