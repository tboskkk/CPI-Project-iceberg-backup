using System;
using System.Collections.Generic;
using System.Linq;
using Disney.Kelowna.Common;
using UnityEditor.AddressableAssets.Settings;

// The title screen has a landscape and a portrait version under the same key, and the content manifest names the pack of
// only one of them. The committed manifest was written for one platform, so a build for another one must swap these lines:
// changing the platform's name in it is not enough.
public static class ManifestOrientation
{
	private const string PackFolder = "assetbundles/generated/";

	// The manifest lines with every orientation asset in a pack replaced by the one the platform shows.
	public static List<string> ForPlatform(IEnumerable<string> manifest, AddressableAssetSettings settings, string platform)
	{
		Dictionary<string, string> wanted = Expected(settings, platform);
		HashSet<string> packs = new HashSet<string>(OrientationPacks(settings, platform));
		HashSet<string> written = new HashSet<string>();
		List<string> result = new List<string>();
		int lastAsset = -1;
		int lastBundle = -1;
		foreach (string line in manifest)
		{
			string kept = line;
			if (line.StartsWith("asset:", StringComparison.Ordinal))
			{
				string key = KeyOf(line);
				string replacement;
				if (wanted.TryGetValue(key, out replacement))
				{
					if (!written.Add(key))
					{
						continue;
					}
					kept = replacement;
				}
				else if (IsOrientationPackLine(line))
				{
					continue;
				}
				lastAsset = result.Count;
			}
			else if (line.StartsWith("bundle:", StringComparison.Ordinal))
			{
				if (packs.Contains(KeyOf(line).Substring("bundle:".Length)))
				{
					continue;
				}
				lastBundle = result.Count;
			}
			result.Add(kept);
		}
		// Later position first, so the other one stays valid.
		string[] newAssets = wanted.Where(pair => !written.Contains(pair.Key)).Select(pair => pair.Value).ToArray();
		string[] newBundles = wanted.Values.Select(PackOf).Distinct().Where(pack => packs.Contains(pack) || !result.Any(line => line.StartsWith("bundle:" + pack + "?", StringComparison.Ordinal))).OrderBy(pack => pack, StringComparer.Ordinal).Select(pack => "bundle:" + pack + "?d=&p=0").ToArray();
		if (lastBundle > lastAsset)
		{
			result.InsertRange(lastBundle + 1, newBundles);
			result.InsertRange(lastAsset + 1, newAssets);
		}
		else
		{
			result.InsertRange(lastAsset + 1, newAssets.Concat(newBundles));
		}
		return result;
	}

	// What is wrong with a manifest for this platform: empty when every orientation asset in a pack loads the right version.
	public static List<string> Problems(IEnumerable<string> manifest, AddressableAssetSettings settings, string platform)
	{
		List<string> problems = new List<string>();
		Dictionary<string, string> wanted = Expected(settings, platform);
		HashSet<string> lines = new HashSet<string>(manifest);
		foreach (string line in wanted.Values)
		{
			if (!lines.Contains(line))
			{
				problems.Add("missing: " + line);
			}
			if (!lines.Any(other => other.StartsWith("bundle:" + PackOf(line) + "?", StringComparison.Ordinal)))
			{
				problems.Add("pack not listed: " + PackOf(line));
			}
		}
		HashSet<string> right = new HashSet<string>(wanted.Values);
		problems.AddRange(lines.Where(line => !right.Contains(line) && (wanted.ContainsKey(KeyOf(line)) || IsOrientationPackLine(line))).Select(line => "wrong version: " + line));
		return problems;
	}

	// Manifest key to manifest line, for each orientation asset in an online pack that this platform shows.
	public static Dictionary<string, string> Expected(AddressableAssetSettings settings, string platform)
	{
		Dictionary<string, string> expected = new Dictionary<string, string>();
		foreach (AddressableAssetEntry entry in OrientationEntries(settings))
		{
			foreach (string line in GenerateManifest.EntryLines(entry, platform))
			{
				expected[KeyOf(line)] = line;
			}
		}
		return expected;
	}

	// The portrait lines a phone needs from a web build. The game makes them from the landscape ones while it starts.
	public static Dictionary<string, string> ExpectedOnWebPhone(AddressableAssetSettings settings)
	{
		return Expected(settings, "android").ToDictionary(pair => pair.Key, pair => pair.Value.Replace("/generated/android/", "/generated/webgl/"));
	}

	// What a phone would miss in a web build's manifest: empty when the game turns it into the portrait one completely.
	public static List<string> WebPhoneProblems(IEnumerable<string> manifest, AddressableAssetSettings settings)
	{
		HashSet<string> lines = new HashSet<string>(manifest.Select(WebPhone.PortraitManifestLine));
		List<string> problems = new List<string>();
		foreach (string line in ExpectedOnWebPhone(settings).Values)
		{
			if (!lines.Contains(line))
			{
				problems.Add("missing on phones: " + line);
			}
			if (!lines.Any(other => other.StartsWith("bundle:" + PackOf(line) + "?", StringComparison.Ordinal)))
			{
				problems.Add("pack not listed on phones: " + PackOf(line));
			}
		}
		problems.AddRange(lines.Where(line => line.Contains("?dl=bundle:") && line.Contains("/resources_landscape")).Select(line => "still landscape on phones: " + line));
		return problems;
	}

	private static IEnumerable<AddressableAssetEntry> OrientationEntries(AddressableAssetSettings settings)
	{
		return settings.groups.Where(group => group != null && ContentProfiles.IsOnlineGroup(group)).SelectMany(group => group.entries).Where(entry => IsOrientationPath(entry.AssetPath));
	}

	// The packs that hold only orientation assets, for either orientation.
	private static IEnumerable<string> OrientationPacks(AddressableAssetSettings settings, string platform)
	{
		return settings.groups.Where(group => group != null && ContentProfiles.IsOnlineGroup(group) && group.entries.Count > 0 && group.entries.All(entry => IsOrientationPath(entry.AssetPath))).Select(group => PackFolder + platform + "/" + group.Name.ToLowerInvariant());
	}

	private static bool IsOrientationPath(string path)
	{
		return !string.IsNullOrEmpty(path) && (path.IndexOf("/Resources_Landscape/", StringComparison.OrdinalIgnoreCase) >= 0 || path.IndexOf("/Resources_Portrait/", StringComparison.OrdinalIgnoreCase) >= 0);
	}

	private static bool IsOrientationPackLine(string line)
	{
		return line.Contains("?dl=bundle:") && (line.Contains("/resources_landscape") || line.Contains("/resources_portrait"));
	}

	private static string KeyOf(string line)
	{
		int end = line.IndexOf('?');
		return end < 0 ? line : line.Substring(0, end);
	}

	private static string PackOf(string line)
	{
		int start = line.IndexOf("&b=", StringComparison.Ordinal) + "&b=".Length;
		int end = line.IndexOf('&', start);
		return end < 0 ? line.Substring(start) : line.Substring(start, end - start);
	}
}
