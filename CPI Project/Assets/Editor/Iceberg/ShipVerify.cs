using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

// Checks a ship step actually produced what it claims. Unity batchmode exits 0 on compile errors and BuildPlayer can
// succeed with a stale player, so a platform counts as built only when these all pass.
public static class ShipVerify
{
	private static readonly Regex logError = new Regex(@"error CS\d+|Build failed|BuildPlayerWindow\+BuildMethodException|Error building Player");
	private static readonly Regex catalogName = new Regex(@"^catalog_.+\.bin$");
	private static readonly Regex packLabel = new Regex("^pack:[a-z0-9][a-z0-9-]{0,39}$");
	private static readonly Regex contentVersion = new Regex("^[0-9a-f]{40}$");

	[Serializable]
	private sealed class Pack
	{
		public string label;
		public long bytes;
	}

	[Serializable]
	private sealed class Packs
	{
		public string contentVersion;
		public Pack[] packs;
	}

	// The editor's log file: the -logFile argument, else Unity's default location. null when it can't be found.
	public static string EditorLogPath()
	{
		string[] args = Environment.GetCommandLineArgs();
		for (int i = 0; i < args.Length - 1; i++)
		{
			if (args[i] == "-logFile")
			{
				return args[i + 1];
			}
		}
		string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
		string linux = Path.Combine(home, ".config", "unity3d", "Editor.log");
		return File.Exists(linux) ? linux : null;
	}

	public static long LogLength(string path)
	{
		return path != null && File.Exists(path) ? new FileInfo(path).Length : 0;
	}

	// The first error line written to the log at or after fromOffset, or null.
	public static string LogErrors(string editorLogPath, long fromOffset)
	{
		if (editorLogPath == null || !File.Exists(editorLogPath))
		{
			return null;
		}
		using (FileStream stream = new FileStream(editorLogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
		{
			if (fromOffset > stream.Length)
			{
				fromOffset = 0;
			}
			stream.Seek(fromOffset, SeekOrigin.Begin);
			using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
			{
				string line;
				while ((line = reader.ReadLine()) != null)
				{
					if (logError.IsMatch(line))
					{
						return line.Trim();
					}
				}
			}
		}
		return null;
	}

	// What ships: an apk is one file; a Linux or Windows player is a small launcher plus the files beside it (GameAssembly,
	// UnityPlayer, the _Data folder). The IL2CPP symbol folders (..._BackUpThisFolder_ButDontShipItWithYourGame, ..._DoNotShip) don't ship.
	public static long PlayerBytes(string playerPath)
	{
		if (!File.Exists(playerPath))
		{
			return 0;
		}
		string extension = Path.GetExtension(playerPath).ToLowerInvariant();
		if (extension == ".apk" || extension == ".aab")
		{
			return new FileInfo(playerPath).Length;
		}
		string folder = Path.GetDirectoryName(playerPath);
		return Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
			.Where(file => !file.Substring(folder.Length).Split(Path.DirectorySeparatorChar).Any(part => part.EndsWith("_ButDontShipItWithYourGame") || part.EndsWith("_DoNotShip")))
			.Sum(file => new FileInfo(file).Length);
	}

	public static string PlayerError(string playerPath)
	{
		if (!File.Exists(playerPath))
		{
			return "The player file is missing: " + playerPath;
		}
		return PlayerBytes(playerPath) < 1024 * 1024 ? "The player is too small to be a player: " + playerPath : null;
	}

	// A base folder as the server's base upload takes it (one platform's files). null when complete.
	public static string BaseError(string baseFolder)
	{
		if (!Directory.Exists(baseFolder))
		{
			return "The base folder is missing: " + baseFolder;
		}
		string[] catalogs = Directory.GetFiles(baseFolder).Where(f => catalogName.IsMatch(Path.GetFileName(f))).ToArray();
		if (catalogs.Length != 1)
		{
			return "Expected exactly one catalog_*.bin in " + baseFolder + ", found " + catalogs.Length + ".";
		}
		if (!File.Exists(Path.ChangeExtension(catalogs[0], ".hash")))
		{
			return Path.GetFileName(Path.ChangeExtension(catalogs[0], ".hash")) + " is missing next to the catalog (the catalog .hash).";
		}
		if (!File.Exists(Path.Combine(baseFolder, "content_state.bin")))
		{
			return "content_state.bin is missing from the base.";
		}
		if (Directory.GetFiles(baseFolder, "*.bundle").Length == 0)
		{
			return "The base has no bundle files.";
		}
		string packsPath = Path.Combine(baseFolder, "packs.json");
		Packs packs = null;
		try
		{
			packs = File.Exists(packsPath) ? JsonUtility.FromJson<Packs>(File.ReadAllText(packsPath)) : null;
		}
		catch (Exception)
		{
		}
		if (packs == null || packs.packs == null || packs.contentVersion == null || !contentVersion.IsMatch(packs.contentVersion))
		{
			return "packs.json is missing or unreadable (needs a 40 hex contentVersion and a packs list).";
		}
		foreach (Pack pack in packs.packs)
		{
			if (pack.label == null || !packLabel.IsMatch(pack.label))
			{
				return "packs.json has a bad pack label: " + pack.label;
			}
		}
		return null;
	}

	public static long FolderBytes(string folder)
	{
		return Directory.Exists(folder) ? Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length) : 0;
	}

	private static string Mb(long bytes)
	{
		return (bytes / 1048576.0).ToString("F0") + " MB";
	}

	public static string Summary(ShipJob job)
	{
		StringBuilder text = new StringBuilder();
		text.AppendLine(job.Mode == "update" ? "Content update " + job.Version + " as release " + job.ReleaseId + ": " + (job.Failed ? "FAILED" : "OK") : "Ship " + job.Mode + " " + job.Version + ": " + (job.Failed ? "FAILED" : "OK"));
		foreach (ShipJob.StepResult step in job.Results)
		{
			if (step.Skipped)
			{
				text.AppendLine("  " + step.Platform + ": nothing changed since the base, nothing to build");
				continue;
			}
			text.AppendLine("  " + step.Platform + ": " + (step.Ok ? (job.Mode == "update" ? "ok, update " + Mb(step.BaseBytes) : "ok, player " + Mb(step.PlayerBytes) + (step.BaseBytes > 0 ? ", base " + Mb(step.BaseBytes) : "")) + ", " + step.Seconds.ToString("F0") + " s" : "FAILED: " + step.Error));
		}
		if (job.Mode == "update" && job.UploadOk)
		{
			text.AppendLine("  uploaded as a ready release: go live from the panel's CDN page");
		}
		else if (job.Upload)
		{
			text.AppendLine("  upload: " + (job.UploadOk ? "done" : string.IsNullOrEmpty(job.UploadError) ? "not run" : "FAILED: " + job.UploadError));
		}
		return text.ToString();
	}
}
