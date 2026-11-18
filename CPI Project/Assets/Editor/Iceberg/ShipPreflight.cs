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
		ProcessStartInfo info = new ProcessStartInfo("git", "-C \"" + repoRoot + "\" status --porcelain") { RedirectStandardOutput = true, UseShellExecute = false };
		List<string> dirty = new List<string>();
		using (Process process = Process.Start(info))
		{
			string output = process.StandardOutput.ReadToEnd();
			process.WaitForExit();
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
