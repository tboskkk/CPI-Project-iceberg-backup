using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEditor.AddressableAssets;

// Snapshots project files and folders (default: the Addressables settings and the client_info stamp) and puts every byte
// back on Dispose. Addressables and the generator rewrite those on every build (group order, profile paths, platform and
// content mode); a release tool must leave the tree clean. A path is a folder (all files under it, recursively; files
// created later are deleted again) or a single file.
public sealed class ProjectStateGuard : IDisposable
{
	public const string AddressablesFolder = "Assets/AddressableAssetsData";
	public const string ClientInfoAsset = "Assets/Generated/Resources/Configuration/client_info.asset";
	// A player build adds an entry to each of these (preloaded assets, render pipeline global settings).
	public const string ProjectSettingsAsset = "ProjectSettings/ProjectSettings.asset";
	public const string UrpGlobalSettingsAsset = "Assets/UniversalRenderPipelineGlobalSettings.asset";

	private readonly List<string> folders = new List<string>();
	private readonly Dictionary<string, byte[]> files = new Dictionary<string, byte[]>();
	private readonly bool reloadAssets;
	private bool disposed;

	private ProjectStateGuard(string[] paths)
	{
		string assets = Path.GetFullPath(UnityEngine.Application.dataPath) + Path.DirectorySeparatorChar;
		foreach (string path in paths)
		{
			string full = Path.IsPathRooted(path) ? path : Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", path));
			if (Directory.Exists(full))
			{
				folders.Add(full);
				foreach (string file in Directory.GetFiles(full, "*", SearchOption.AllDirectories))
				{
					files[file] = File.ReadAllBytes(file);
				}
			}
			else if (File.Exists(full))
			{
				files[full] = File.ReadAllBytes(full);
			}
			else
			{
				throw new FileNotFoundException("cannot snapshot a missing path: " + full);
			}
			reloadAssets |= Path.GetFullPath(full).StartsWith(assets, StringComparison.Ordinal);
		}
	}

	// With no paths: the Addressables folder and the client_info asset.
	public static ProjectStateGuard Snapshot(params string[] paths)
	{
		return new ProjectStateGuard(paths.Length == 0 ? new[] { AddressablesFolder, ClientInfoAsset, ProjectSettingsAsset, UrpGlobalSettingsAsset } : paths);
	}

	private IEnumerable<string> CurrentFiles()
	{
		return folders.SelectMany(folder => Directory.GetFiles(folder, "*", SearchOption.AllDirectories)).Concat(files.Keys.Where(File.Exists)).Distinct();
	}

	public bool IsClean
	{
		get
		{
			string[] now = CurrentFiles().ToArray();
			if (now.Length != files.Count)
			{
				return false;
			}
			foreach (string file in now)
			{
				byte[] original;
				if (!files.TryGetValue(file, out original) || !File.ReadAllBytes(file).AsSpan().SequenceEqual(original))
				{
					return false;
				}
			}
			return true;
		}
	}

	public void Dispose()
	{
		if (disposed)
		{
			return;
		}
		disposed = true;
		foreach (string file in CurrentFiles().Where(file => !files.ContainsKey(file)).ToList())
		{
			File.Delete(file);
		}
		foreach (KeyValuePair<string, byte[]> entry in files)
		{
			Directory.CreateDirectory(Path.GetDirectoryName(entry.Key));
			if (!File.Exists(entry.Key) || !File.ReadAllBytes(entry.Key).AsSpan().SequenceEqual(entry.Value))
			{
				File.WriteAllBytes(entry.Key, entry.Value);
			}
		}
		foreach (string folder in folders)
		{
			foreach (string dir in Directory.GetDirectories(folder, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length))
			{
				if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any())
				{
					Directory.Delete(dir);
				}
			}
		}
		if (reloadAssets)
		{
			// The files are back, but a loaded asset that was edited in memory (the Addressables settings are) keeps its edits and
			// would be saved again later. Reimporting an asset whose file didn't change doesn't reload it: unload it first.
			string assetsRoot = Path.GetFullPath(UnityEngine.Application.dataPath) + Path.DirectorySeparatorChar;
			foreach (string file in files.Keys)
			{
				string full = Path.GetFullPath(file);
				// Only the top-level assets of a folder (the Addressables settings) and single-file entries: unloading the 190 group
				// assets below it would leave the settings holding stale references to them.
				bool topLevel = !folders.Any(folder => full.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal)) || folders.Contains(Path.GetDirectoryName(full));
				if (topLevel && full.StartsWith(assetsRoot, StringComparison.Ordinal) && full.EndsWith(".asset", StringComparison.Ordinal))
				{
					string assetPath = "Assets/" + full.Substring(assetsRoot.Length).Replace(Path.DirectorySeparatorChar, '/');
					UnityEngine.Object loaded = AssetDatabase.LoadMainAssetAtPath(assetPath);
					if (loaded is ScriptableObject)
					{
						Resources.UnloadAsset(loaded);
					}
					AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
				}
			}
			AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
			AddressableAssetSettingsDefaultObject.GetSettings(true);
		}
	}
}
