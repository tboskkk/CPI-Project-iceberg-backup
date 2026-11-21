using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Disney.Kelowna.Common;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

// The arguments of a ship, from the window or the headless twin:
//   Unity -batchmode -nographics -projectPath <proj> -executeMethod IcebergBuild.ShipFromArgs -mode online|offline -out <folder>
//         [-platforms StandaloneLinux64,Android] [-upload] [-allow-dirty <substring>]... -logFile <log>
public sealed class ShipArgs
{
	public string Mode;
	public string[] Platforms;
	public string OutDir;
	public bool Upload;
	// Online only: the server the player talks to, baked into the build, and whether the debug menu is in it.
	public string ServerUrl;
	public bool DebugMenu;
	// Paths (substrings of a git status line) that may stay uncommitted. Empty for a real release.
	public List<string> AllowDirty = new List<string>();

	private static readonly string[] known = { "StandaloneLinux64", "StandaloneWindows64", "Android" };

	public static ShipArgs Parse(string[] args)
	{
		ShipArgs parsed = new ShipArgs();
		string platforms = null;
		for (int i = 0; i < args.Length; i++)
		{
			string next = i + 1 < args.Length ? args[i + 1] : null;
			switch (args[i])
			{
			case "-mode": parsed.Mode = next; break;
			case "-platforms": platforms = next; break;
			case "-out": parsed.OutDir = next; break;
			case "-upload": parsed.Upload = true; break;
			case "-server-url": parsed.ServerUrl = next; break;
			case "-debug-menu": parsed.DebugMenu = true; break;
			case "-allow-dirty":
				if (next != null) parsed.AllowDirty.Add(next);
				break;
			}
		}
		if (parsed.Mode != "online" && parsed.Mode != "offline")
		{
			throw new ArgumentException("-mode must be online or offline");
		}
		if (string.IsNullOrEmpty(parsed.OutDir))
		{
			throw new ArgumentException("-out <folder> is required");
		}
		parsed.Platforms = platforms == null ? new[] { EditorUserBuildSettings.activeBuildTarget.ToString() } : platforms.Split(',').Select(p => p.Trim()).Where(p => p.Length > 0).ToArray();
		foreach (string platform in parsed.Platforms)
		{
			if (!known.Contains(platform))
			{
				throw new ArgumentException("unknown platform " + platform + " (use " + string.Join(", ", known) + ")");
			}
		}
		return parsed;
	}
}

public static class ShipRunner
{
	public static string RepoRoot()
	{
		return Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
	}

	// null when the folder is fine to write builds into: absolute, and not inside the Unity project or the repo.
	public static string OutputFolderError(string outDir)
	{
		if (string.IsNullOrWhiteSpace(outDir) || !Path.IsPathRooted(outDir))
		{
			return "The output folder must be an absolute path (it is '" + outDir + "').";
		}
		string full = Path.GetFullPath(outDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
		string project = Path.GetFullPath(Path.Combine(Application.dataPath, "..")).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
		return full.StartsWith(project, StringComparison.Ordinal) ? "The output folder must be outside the Unity project (" + outDir + ")." : null;
	}

	// Everything that stops a ship before it starts, as messages. Empty means go.
	public static List<string> Refusals(ShipArgs args, string repoRoot, string version, string[] installed = null)
	{
		List<string> refusals = new List<string>();
		string versionError = ShipPreflight.VersionError(version, args.Mode);
		if (versionError != null)
		{
			refusals.Add(versionError);
		}
		if (ClientInfo.IsOnlineMode(args.Mode))
		{
			string urlError = BakedServer.UrlError(args.ServerUrl, args.DebugMenu);
			if (urlError != null)
			{
				refusals.Add("Server URL: " + urlError);
			}
		}
		string outputError = OutputFolderError(args.OutDir);
		if (outputError != null)
		{
			refusals.Add(outputError);
		}
		if (ClientInfo.IsOnlineMode(args.Mode))
		{
			foreach (string error in PartiesJson.ProjectErrors())
			{
				refusals.Add("Party catalog: " + error);
			}
		}
		foreach (string line in ShipPreflight.DirtyFiles(repoRoot))
		{
			if (!args.AllowDirty.Any(allowed => line.Contains(allowed)))
			{
				refusals.Add("Uncommitted: " + line);
			}
		}
		foreach (string platform in args.Platforms)
		{
			if (!(installed ?? ShipJob.InstalledPlatforms()).Contains(platform))
			{
				refusals.Add("The Unity module for " + platform + " is not installed.");
			}
		}
		for (int i = 0; i < SceneManager.sceneCount; i++)
		{
			Scene scene = SceneManager.GetSceneAt(i);
			if (scene.isDirty)
			{
				refusals.Add("Unsaved scene '" + scene.name + "': save or close it (a build would stop on Unity's Unsaved Scenes dialog).");
			}
		}
		return refusals;
	}

	// Throws with every refusal, else starts the job (which may switch platform and resume after a reload).
	public static ShipJob Begin(ShipArgs args, bool headless = false)
	{
		// Unsaved editor changes (the version in Player Settings, say) would otherwise pass the clean-tree check and be shipped.
		AssetDatabase.SaveAssets();
		List<string> refusals = Refusals(args, RepoRoot(), PlayerSettings.bundleVersion);
		if (refusals.Count > 0)
		{
			throw new InvalidOperationException(string.Join("\n", refusals));
		}
		return ShipJob.Start(args.Mode, args.Platforms, args.OutDir, args.Upload, headless, args.ServerUrl, args.DebugMenu);
	}
}
