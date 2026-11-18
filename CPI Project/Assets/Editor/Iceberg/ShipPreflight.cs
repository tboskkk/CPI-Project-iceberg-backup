using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.RegularExpressions;

// What a ship build checks before it starts: the git tree is clean, and an Online build's version has a 4th number
// (an Online and an Offline build must never share a client version, spec 3.2).
public static class ShipPreflight
{
	private static readonly Regex fourParts = new Regex(@"^\d+\.\d+\.\d+\.\d+$");

	// Every uncommitted path: modified, staged and untracked. Ignored files don't count.
	public static IReadOnlyList<string> DirtyFiles(string repoRoot)
	{
		// --untracked-files=all: the user's git config may hide them. A git failure is an error, never "clean".
		ProcessStartInfo info = new ProcessStartInfo("git", "-C \"" + repoRoot + "\" status --porcelain --untracked-files=all") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
		List<string> dirty = new List<string>();
		using (Process process = Process.Start(info))
		{
			string errors = null;
			process.ErrorDataReceived += (sender, e) => { if (e.Data != null) errors = (errors ?? "") + e.Data; };
			process.BeginErrorReadLine();
			string output = process.StandardOutput.ReadToEnd();
			process.WaitForExit();
			if (process.ExitCode != 0)
			{
				throw new InvalidOperationException("git status failed in " + repoRoot + " (exit " + process.ExitCode + "): " + errors);
			}
			foreach (string line in output.Split('\n'))
			{
				if (line.Trim().Length > 0)
				{
					dirty.Add(line.TrimEnd('\r'));
				}
			}
		}
		return dirty;
	}

	// null when the version is fine for the mode ("online" or "offline"), else the message to show.
	public static string VersionError(string version, string mode)
	{
		if (string.IsNullOrWhiteSpace(version))
		{
			return "The project has no version (PlayerSettings.bundleVersion is empty).";
		}
		if (mode == "online" && !fourParts.IsMatch(version))
		{
			return "Online builds need a 4-part version (for example 1.17.2.1); this project is " + version + ". Offline and Online must never share a version.";
		}
		return null;
	}
}
