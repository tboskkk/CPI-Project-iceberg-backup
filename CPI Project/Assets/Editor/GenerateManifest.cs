using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;
using Application = UnityEngine.Application;

public class GenerateManifest
{
    public class ManifestData
    {
        public List<string> assets { get; set; }
    }

    private static readonly string[] localizedResourceLanguageSuffixes = new[]
    {
        "_en_us",
        "_pt_br",
        "_fr_fr",
        "_es_la"
    };

    private static readonly HashSet<string> localizedResourceGenericKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "disneyshop/images/disneyshop_bighero6_logo",
        "disneyshop/images/disneyshop_cars3_logo",
        "disneyshop/images/disneyshop_descendants2_logo",
        "disneyshop/images/disneyshop_ducktales_logo",
        "disneyshop/images/disneyshop_elena_logo",
        "disneyshop/images/disneyshop_findingdory_logo",
        "disneyshop/images/disneyshop_frozen_logo",
        "disneyshop/images/disneyshop_monstersinc_logo",
        "disneyshop/images/disneyshop_olaf_logo",
        "disneyshop/images/disneyshop_tangled_logo",
        "disneyshop/images/disneyshop_toystory_logo",
        "disneyshop/images/disneyshop_zootopia_logo",
        "images/sharedassets_cpilogo",
        "images/homescreen_cpilogo",
        "images/logincreate_disneylogo",
        "images/logincreate_disneylogo_gold",
        "textures/bighero6",
        "textures/disneystoresigndescendantscotillion",
        "textures/disneystoresignolafsfrozenadventure",
        "textures/ducktalessign"
    };

    // Bundle dependencies, quests uses these for loading stuff like images and such.
    private static readonly Dictionary<string, string> bundleDependenciesTemplate = new Dictionary<string, string>
    {
        { "assetbundles/generated/PLATFORM/quest.sa.unity3d", "assetbundles/generated/PLATFORM/mascot.sa.unity3d" },
        { "assetbundles/generated/PLATFORM/questmascotitem_rookie.sa.unity3d", "assetbundles/generated/PLATFORM/questmascotitem_rockhopper.sa.unity3d" },
        { "assetbundles/generated/PLATFORM/tasks.sa.unity3d", "assetbundles/generated/PLATFORM/mascot.sa.unity3d" },
        { "assetbundles/generated/PLATFORM/quest/auntarctic.sa.unity3d", "assetbundles/generated/PLATFORM/quest/auntarctic/c02q04.sa.unity3d" },
        { "assetbundles/generated/PLATFORM/quest/auntarctic/c01q01.sa.unity3d", "assetbundles/generated/PLATFORM/mascot.sa.unity3d" },
        { "assetbundles/generated/PLATFORM/quest/auntarctic/c01q02.sa.unity3d", "assetbundles/generated/PLATFORM/mascot.sa.unity3d" },
        { "assetbundles/generated/PLATFORM/quest/auntarctic/c01q04.sa.unity3d", "assetbundles/generated/PLATFORM/mascot.sa.unity3d,assetbundles/generated/PLATFORM/quest/rockhopper/c01q01.sa.unity3d" },
        { "assetbundles/generated/PLATFORM/quest/auntarctic/c02q03.sa.unity3d", "assetbundles/generated/PLATFORM/quest/rockhopper/c01q01.sa.unity3d" },
        { "assetbundles/generated/PLATFORM/quest/auntarctic/c02q04.sa.unity3d", "assetbundles/generated/PLATFORM/mascot.sa.unity3d,assetbundles/generated/PLATFORM/quest.sa.unity3d,assetbundles/generated/PLATFORM/quest/auntarctic.sa.unity3d,assetbundles/generated/PLATFORM/quest/auntarctic/c02q02.sa.unity3d" },
        { "assetbundles/generated/PLATFORM/quest/auntarctic/c02q06.sa.unity3d", "assetbundles/generated/PLATFORM/mascot.sa.unity3d,assetbundles/generated/PLATFORM/quest/auntarctic/c02q02.sa.unity3d" },
        { "assetbundles/generated/PLATFORM/quest/auntarctic/c02q07.sa.unity3d", "assetbundles/generated/PLATFORM/quest.sa.unity3d" },
        { "assetbundles/generated/PLATFORM/quest/auntarctic/c02q08.sa.unity3d", "assetbundles/generated/PLATFORM/quest/auntarctic/c02q01.sa.unity3d" },
        { "assetbundles/generated/PLATFORM/quest/auntarctic/c02q10.sa.unity3d", "assetbundles/generated/PLATFORM/quest/auntarctic/c02q02.sa.unity3d,assetbundles/generated/PLATFORM/quest/auntarctic/c02q04.sa.unity3d,assetbundles/generated/PLATFORM/quest/auntarctic/c02q05.sa.unity3d,assetbundles/generated/PLATFORM/quest/auntarctic/c02q06.sa.unity3d,assetbundles/generated/PLATFORM/quest/auntarctic/c02q07.sa.unity3d,assetbundles/generated/PLATFORM/quest/rockhopper/c01q01.sa.unity3d" },
        { "assetbundles/generated/PLATFORM/quest/djcadence/c01q01.sa.unity3d", "assetbundles/generated/PLATFORM/quest/djcadence/c01q05.sa.unity3d" },
        { "assetbundles/generated/PLATFORM/quest/djcadence/c01q02.sa.unity3d", "assetbundles/generated/PLATFORM/mascot.sa.unity3d,assetbundles/generated/PLATFORM/quest/djcadence/c01q03.sa.unity3d" },
        { "assetbundles/generated/PLATFORM/quest/djcadence/c01q05.sa.unity3d", "assetbundles/generated/PLATFORM/igloo.sa.unity3d,assetbundles/generated/PLATFORM/mascot.sa.unity3d,assetbundles/generated/PLATFORM/quest/rockhopper/c01q01.sa.unity3d" },
        { "assetbundles/generated/PLATFORM/quest/rockhopper/c01q03.sa.unity3d", "assetbundles/generated/PLATFORM/mascot.sa.unity3d" },
        { "assetbundles/generated/PLATFORM/quest/rockhopper/c01q06.sa.unity3d", "assetbundles/generated/PLATFORM/quest/rockhopper/c01q04.sa.unity3d" },
        { "assetbundles/generated/PLATFORM/quest/rockhopper/c01q08.sa.unity3d", "assetbundles/generated/PLATFORM/quest/rockhopper/c01q07.sa.unity3d" },
        { "assetbundles/generated/PLATFORM/quest/rookie/c01q01.sa.unity3d", "assetbundles/generated/PLATFORM/quest/rockhopper/c01q01.sa.unity3d,assetbundles/generated/PLATFORM/quest/rookie/c01q05.sa.unity3d" },
        { "assetbundles/generated/PLATFORM/quest/rookie/c01q05.sa.unity3d", "assetbundles/generated/PLATFORM/quest/auntarctic/c02q02.sa.unity3d" },
        { "assetbundles/generated/PLATFORM/quest/rookie/c02q03.sa.unity3d", "assetbundles/generated/PLATFORM/quest/rockhopper/c01q01.sa.unity3d" },
        { "assetbundles/generated/PLATFORM/quest/rookie/c02q05.sa.unity3d", "assetbundles/generated/PLATFORM/quest/rockhopper/c01q01.sa.unity3d,assetbundles/generated/PLATFORM/quest/rookie/c02q03.sa.unity3d" }
    };

    [MenuItem("Project/Generate Client Content Manifest/Generate With New SHA-1 Hash")]
    public static void GenerateManifestFileWithNewHash()
    {
        GenerateManifestFile(true);
    }

    [MenuItem("Project/Generate Client Content Manifest/Generate Without New SHA-1 Hash")]
    public static void GenerateManifestFileWithoutNewHash()
    {
        GenerateManifestFile(false);
    }

    private static void GenerateManifestFile(bool newHash)
    {
        GenerateManifestFile(null, newHash);
    }

    public static void GenerateManifestFile()
    {
        GenerateManifestFile(null, true);
    }

    // The given content version (one per ship, shared by all its platforms), or, when none is given, the SHA-1 of the
    // timestamp as before. A malformed one is refused.
    internal static string ContentVersionFor(string given, string timestamp)
    {
        if (given != null)
        {
            if (!System.Text.RegularExpressions.Regex.IsMatch(given, "^[0-9a-f]{40}$"))
            {
                throw new ArgumentException("content version must be 40 lowercase hex characters: " + given);
            }
            return given;
        }
        using var sha = SHA1.Create();
        return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(timestamp))).Replace("-", "").ToLower();
    }

    // A ship picks one content version when it starts, so every platform it builds carries the same one: the server takes a
    // base only when all its platforms agree.
    internal static string ShipContentVersion(string version, string startedUtc)
    {
        return ContentVersionFor(null, version + "|" + startedUtc);
    }

    public static void GenerateManifestFile(string contentVersion)
    {
        GenerateManifestFile(contentVersion, true);
    }

    // newHash false keeps the content version already in ContentVersion.txt.
    private static void GenerateManifestFile(string contentVersion, bool newHash)
    {
        string EmbeddedManifest = Application.dataPath + "/Generated/Resources/Configuration/";
        string manifestFilePath = Path.Combine(EmbeddedManifest, "embedded_content_manifest.txt");
        string manifestFileJsonPath = Path.Combine(EmbeddedManifest, "embedded_content_manifest.json.json");
        string ContentVersionPath = Application.dataPath + "/Game/Resources/Configuration/ContentVersion.txt";

        string platformFolder = GetPlatformFolderFromActiveBuildTarget();
        if (platformFolder == "unknown")
        {
            Debug.LogError("Unknown platform, aborting manifest generation.");
            return;
        }

        Dictionary<string, string> bundleDependencies = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in bundleDependenciesTemplate)
        {
            string k = (kv.Key ?? "").Replace("PLATFORM", platformFolder).Replace("\\", "/").ToLower();

            string v = kv.Value ?? "";
            if (!string.IsNullOrEmpty(v))
            {
                var parts = v.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                             .Select(s => s.Trim())
                             .Select(s => (s ?? "").Replace("PLATFORM", platformFolder).Replace("\\", "/").ToLower());
                v = string.Join(",", parts);
            }
            v = (v ?? "").Replace("\\", "/").ToLower();

            if (!string.IsNullOrEmpty(k))
                bundleDependencies[k] = v;
        }

        string hash;
        if (newHash)
        {
            hash = ContentVersionFor(contentVersion, DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString());
        }
        else
        {
            hash = File.Exists(ContentVersionPath) ? File.ReadAllText(ContentVersionPath).Trim() : "";
            if (string.IsNullOrEmpty(hash))
            {
                Debug.LogError("No existing SHA-1 hash in " + ContentVersionPath + ", aborting manifest generation.");
                return;
            }
        }

        try
        {
            HashSet<string> writtenLines = new HashSet<string>();
            HashSet<string> writtenAssetKeys = new HashSet<string>();
            List<string> assetLines = new List<string>();
            using (StreamWriter writer = new StreamWriter(manifestFilePath))
            {
                // Process Resources assets
                string[] guids = AssetDatabase.FindAssets("", new[] { "Assets" });
                for (int i = 0; i < guids.Length; i++)
                {
                    string guid = guids[i];
                    string assetPath = AssetDatabase.GUIDToAssetPath(guid);

                    if (AssetDatabase.IsValidFolder(assetPath))
                        continue;

                    // An online asset never routes to the www-bundle device, even when it still sits under a Resources folder.
                    if (IsOnlineAsset(AddressableAssetSettingsDefaultObject.Settings, guid))
                        continue;

                    string lowerPath = assetPath.ToLower();
                    if (lowerPath.Contains("textmesh pro/resources") || lowerPath.Contains("zfbrowser/"))
                        continue;

                    bool isOrientationResource = TryGetOrientationResourceFolder(assetPath, out string resourceOrientation, out string orientationFolder);
                    if (!lowerPath.Contains("/resources/") && !isOrientationResource)
                        continue;

                    if (isOrientationResource && !string.Equals(resourceOrientation, GetOrientationForPlatform(platformFolder), StringComparison.OrdinalIgnoreCase))
                        continue;

                    string relative = isOrientationResource
                        ? GetRelativePathInOrientationResourceFolder(assetPath, orientationFolder)
                        : GetRelativePathInResources(assetPath);
                    if (string.IsNullOrEmpty(relative))
                        continue;

                    string dir = Path.GetDirectoryName(relative)?.Replace("\\", "/");
                    string fileWithNoExt = Path.GetFileNameWithoutExtension(relative);
                    string ext = Path.GetExtension(relative).TrimStart('.').ToLower();

                    string assetPartNoExt = string.IsNullOrEmpty(dir)
                        ? fileWithNoExt.ToLower()
                        : $"{dir}/{fileWithNoExt}".ToLower();

                    string assetLine = $"asset:{assetPartNoExt}?dl=res&x={ext}".ToLowerInvariant();
                    if (TryGetLocalizedResourceGenericKey(assetPartNoExt, out string genericLocalizedKey))
                    {
                        string localizedAssetLine = GetLocalizedResourceManifestLine(genericLocalizedKey, ext);
                        if (!writtenLines.Contains(localizedAssetLine))
                        {
                            writtenLines.Add(localizedAssetLine);
                            writer.WriteLine(localizedAssetLine);
                            assetLines.Add(localizedAssetLine);
                        }
                    }

                    if (!writtenLines.Contains(assetLine))
                    {
                        writtenLines.Add(assetLine);
                        writer.WriteLine(assetLine);

                        assetLines.Add(assetLine);
                    }
                }

                string forcedMissingResource = "asset:rewards/rewardpopup/itemrewardpopupbg_default?dl=res&x=prefab".ToLower();
                if (!writtenLines.Contains(forcedMissingResource))
                {
                    writtenLines.Add(forcedMissingResource);
                    writer.WriteLine(forcedMissingResource);
                    assetLines.Add(forcedMissingResource);
                }

                UniqueKeyLines(assetLines, writtenAssetKeys, out int _);
                AddressableAssetSettings addressableSettings = AddressableAssetSettingsDefaultObject.Settings;
                if (addressableSettings == null)
                {
                    throw new InvalidOperationException("Addressables settings were not found.");
                }
                foreach (AddressableAssetGroup group in addressableSettings.groups)
                {
                    if (group == null ||
                        group.Name.StartsWith("CDN/", StringComparison.OrdinalIgnoreCase) ||
                        (group.Name.IndexOf(".sa.unity3d.txt", StringComparison.OrdinalIgnoreCase) < 0 && !ContentProfiles.IsOnlineGroup(group)))
                    {
                        continue;
                    }

                    string groupBundlePath = GetLegacyBundlePath(group.Name, platformFolder);
                    foreach (AddressableAssetEntry entry in group.entries)
                    {
                        string bundlePath = GetLegacyBundlePath(entry, platformFolder);
                        if (!string.IsNullOrEmpty(bundlePath))
                        {
                            groupBundlePath = bundlePath;
                            break;
                        }
                    }

                    HashSet<string> bundlePaths = new HashSet<string>();
                    int groupAssetCount = 0;
                    foreach (AddressableAssetEntry entry in group.entries)
                    {
                        List<string> entryLines = EntryLines(entry, platformFolder, groupBundlePath, out string bundlePathForManifest);
                        if (entryLines.Count == 0)
                        {
                            continue;
                        }
                        bundlePaths.Add(bundlePathForManifest);
                        groupAssetCount++;
                        List<string> uniqueLines = UniqueKeyLines(entryLines, writtenAssetKeys, out int droppedForKey);
                        foreach (string entryLine in uniqueLines)
                        {
                            if (writtenLines.Add(entryLine))
                            {
                                writer.WriteLine(entryLine);
                            }
                        }
                        // An identical repeated line (the generic localized key of es_LA/fr_FR variants) is normal; only a
                        // different line under the same key is a real conflict worth a warning.
                        if (droppedForKey > 0 && entryLines.Any(l => !uniqueLines.Contains(l) && !writtenLines.Contains(l)))
                        {
                            Debug.LogWarning("Manifest: " + entry.AssetPath + " has the same key as an asset in an earlier group; the first one is kept");
                        }
                    }

                    if (groupAssetCount > 0)
                    {
                        foreach (string bundlePathForManifest in bundlePaths)
                        {
                            string dValue = bundleDependencies.TryGetValue(bundlePathForManifest, out string dependencies) ? dependencies : "";
                            string bundleLine = $"bundle:{bundlePathForManifest}?d={dValue}&p=0";
                            if (writtenLines.Add(bundleLine))
                            {
                                writer.WriteLine(bundleLine);
                            }
                        }
                    }
                }

                EditorUtility.ClearProgressBar();
            }

            File.AppendAllLines(manifestFilePath, new[]
            {
                "baseuri:",
                $"contentversion:{hash}",
                "contentmanifesthash:"
            });

            EditorUtility.ClearProgressBar();
            Debug.Log("Manifest generated: " + manifestFilePath);

            var manifest = new ManifestData { assets = assetLines };
            string jsonOutput = JsonConvert.SerializeObject(manifest, Formatting.Indented);
            File.WriteAllText(manifestFileJsonPath, jsonOutput);

            Debug.Log("Manifest Json generated: " + manifestFileJsonPath);

            if (newHash)
            {
                File.WriteAllText(ContentVersionPath, hash);

                Debug.Log($"ContentVersion got updated with new sha-1: {hash} and at path: {ContentVersionPath}");
            }
            else
            {
                Debug.Log($"ContentVersion kept existing sha-1: {hash} at path: {ContentVersionPath}");
            }

            AssetDatabase.Refresh();
        }
        catch (Exception e)
        {
            EditorUtility.ClearProgressBar();
            Debug.LogError("Error generating manifest file: " + e.Message);
        }
    }

    // True when the asset is an entry of an online-<area> group.
    // The runtime manifest map is keyed by the asset key and throws on a repeat, so two groups holding same-named assets
    // (Holiday and Halloween both ship UnlitDynamicObjectNoFOG.mat) must not both write a line. First one per key wins.
    // Non-asset lines (bundle:...) pass through untouched. seenKeys carries across calls.
    internal static List<string> UniqueKeyLines(IEnumerable<string> lines, ISet<string> seenKeys, out int dropped)
    {
        List<string> kept = new List<string>();
        dropped = 0;
        foreach (string line in lines)
        {
            if (line.StartsWith("asset:", StringComparison.Ordinal))
            {
                int q = line.IndexOf('?');
                string key = q > 0 ? line.Substring(0, q) : line;
                if (!seenKeys.Add(key))
                {
                    dropped++;
                    continue;
                }
            }
            kept.Add(line);
        }
        return kept;
    }

    internal static bool IsOnlineAsset(AddressableAssetSettings settings, string guid)
    {
        AddressableAssetEntry entry = settings == null ? null : settings.FindAssetEntry(guid);
        return entry != null && ContentProfiles.IsOnlineGroup(entry.parentGroup);
    }

    internal static List<string> EntryLines(AddressableAssetEntry entry, string platformFolder)
    {
        return EntryLines(entry, platformFolder, null, out _);
    }

    // The manifest lines for one Addressables entry: a localized line first when its key is a localized resource, then its
    // own asset line (dl=bundle:sa-bundle). The entry's bundle is the one its .sa.unity3d.txt label names, else
    // fallbackBundlePath, else the bundle named after its group. Empty for entries without an asset path (and for folders).
    internal static List<string> EntryLines(AddressableAssetEntry entry, string platformFolder, string fallbackBundlePath, out string bundlePath)
    {
        List<string> lines = new List<string>();
        bundlePath = null;
        string entryAssetPath = entry.AssetPath;
        if (string.IsNullOrEmpty(entryAssetPath) || AssetDatabase.IsValidFolder(entryAssetPath))
        {
            return lines;
        }
        if (!entryAssetPath.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Addressable asset path is outside the Assets folder: " + entryAssetPath);
        }

        string assetPath = entryAssetPath.Replace("\\", "/");
        string assetPart = GetAssetPart(assetPath);
        // Like a Resources_Landscape / Resources_Portrait asset's dl=res line: only the platform's orientation is in the
        // manifest, and its key is relative to the orientation folder.
        if (TryGetOrientationResourceFolder(assetPath, out string orientation, out string orientationFolder))
        {
            if (!string.Equals(orientation, GetOrientationForPlatform(platformFolder), StringComparison.OrdinalIgnoreCase))
            {
                return lines;
            }
            string relative = GetRelativePathInOrientationResourceFolder(assetPath, orientationFolder);
            if (!string.IsNullOrEmpty(relative))
            {
                assetPart = Path.Combine(Path.GetDirectoryName(relative) ?? "", Path.GetFileNameWithoutExtension(relative)).Replace("\\", "/").ToLowerInvariant();
            }
        }
        string extForX = Path.GetExtension(assetPath).TrimStart('.').ToLowerInvariant();
        string pFolder = assetPath.Substring("Assets/".Length).ToLowerInvariant()
            .Replace("/" + assetPart + "." + extForX, "");
        bundlePath = GetLegacyBundlePath(entry, platformFolder);
        if (string.IsNullOrEmpty(bundlePath))
        {
            bundlePath = !string.IsNullOrEmpty(fallbackBundlePath) ? fallbackBundlePath : GetLegacyBundlePath(entry.parentGroup.Name, platformFolder);
        }
        if (TryGetLocalizedResourceGenericKey(assetPart, out string genericLocalizedKey))
        {
            lines.Add(GetLocalizedAddressableManifestLine(genericLocalizedKey, extForX, bundlePath, pFolder));
        }
        lines.Add($"asset:{assetPart}?dl=bundle:sa-bundle&x={extForX}&b={bundlePath}&p={pFolder}");
        return lines;
    }

    // The manifest line for an Addressables asset: its key, extension, bundle and path prefix (the address is the lowercased asset path).
    internal static string BuildBundleAssetLine(string assetPath, string bundleKey)
    {
        assetPath = assetPath.Replace("\\", "/");
        string assetPart = GetAssetPart(assetPath);
        string extForX = Path.GetExtension(assetPath).TrimStart('.').ToLowerInvariant();
        string pFolder = assetPath.Substring("Assets/".Length).ToLowerInvariant()
            .Replace("/" + assetPart + "." + extForX, "");
        return $"asset:{assetPart}?dl=bundle:sa-bundle&x={extForX}&b={bundleKey}&p={pFolder}";
    }

    private static string GetAssetPart(string assetPath)
    {
        string[] folders = assetPath.Replace("\\", "/").Split('/');
        int assetBundlesIndex = Array.FindIndex(folders, folder => string.Equals(folder, "AssetBundles", StringComparison.OrdinalIgnoreCase));
        string assetPart = assetBundlesIndex >= 0
            ? string.Join("/", folders.Skip(assetBundlesIndex + 1))
            : Path.GetFileName(assetPath);
        return Path.Combine(Path.GetDirectoryName(assetPart) ?? "", Path.GetFileNameWithoutExtension(assetPart))
            .Replace("\\", "/").ToLowerInvariant();
    }

    private static string GetLegacyBundlePath(AddressableAssetEntry entry, string platformFolder)
    {
        foreach (string label in entry.labels)
        {
            if (label.EndsWith(".sa.unity3d.txt", StringComparison.OrdinalIgnoreCase))
            {
                return $"assetbundles/generated/{platformFolder}/{label.Substring(0, label.Length - ".txt".Length)}".ToLowerInvariant();
            }
        }
        return null;
    }

    private static string GetLegacyBundlePath(string groupName, string platformFolder)
    {
        string bundleFileName = groupName;
        if (bundleFileName.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
        {
            bundleFileName = bundleFileName.Substring(0, bundleFileName.Length - ".txt".Length);
        }
        return $"assetbundles/generated/{platformFolder}/{bundleFileName}".ToLowerInvariant();
    }

    private static string GetRelativePathInResources(string assetPath)
    {
        int idx = assetPath.ToLower().IndexOf("/resources/");
        if (idx == -1) return null;
        return assetPath.Substring(idx + "/resources/".Length).Replace("\\", "/");
    }

    private static string GetRelativePathInOrientationResourceFolder(string assetPath, string orientationFolder)
    {
        string normalizedPath = assetPath.Replace("\\", "/");
        int idx = normalizedPath.IndexOf(orientationFolder + "/", StringComparison.OrdinalIgnoreCase);
        if (idx == -1) return null;
        return normalizedPath.Substring(idx + orientationFolder.Length + 1);
    }

    private static bool TryGetLocalizedResourceGenericKey(string assetPartNoExt, out string genericKey)
    {
        for (int i = 0; i < localizedResourceLanguageSuffixes.Length; i++)
        {
            string suffix = localizedResourceLanguageSuffixes[i];
            if (assetPartNoExt.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                string candidate = assetPartNoExt.Substring(0, assetPartNoExt.Length - suffix.Length);
                if (localizedResourceGenericKeys.Contains(candidate))
                {
                    genericKey = candidate.ToLowerInvariant();
                    return true;
                }
                break;
            }
        }

        genericKey = null;
        return false;
    }

    private static string GetLocalizedResourceManifestLine(string genericKey, string ext)
    {
        return $"asset:{genericKey}?dl=res&x={ext.ToLowerInvariant()}&l=true&ld=en_US";
    }

    private static string GetLocalizedAddressableManifestLine(string genericKey, string ext, string bundlePath, string pathPrefix)
    {
        return $"asset:{genericKey}?dl=bundle:sa-bundle&x={ext.ToLowerInvariant()}&b={bundlePath}&p={pathPrefix}&l=true&ld=en_US";
    }

    private static bool TryGetOrientationResourceFolder(string assetPath, out string orientation, out string folderName)
    {
        string normalizedPath = assetPath.Replace("\\", "/");
        string[] variants = { "resources_portrait", "resources_landscape" };
        foreach (string variant in variants)
        {
            if (normalizedPath.StartsWith(variant + "/", StringComparison.OrdinalIgnoreCase) ||
                normalizedPath.IndexOf("/" + variant + "/", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                orientation = variant == "resources_portrait" ? "portrait" : "landscape";
                folderName = variant;
                return true;
            }
        }

        orientation = null;
        folderName = null;
        return false;
    }

    private static string GetOrientationForPlatform(string platformFolder)
    {
        if (platformFolder == "android" || platformFolder == "ios")
            return "portrait";

        return "landscape";
    }

    private static string GetPlatformFolderFromActiveBuildTarget()
    {
        BuildTarget t = EditorUserBuildSettings.activeBuildTarget;

        if (t == BuildTarget.StandaloneWindows || t == BuildTarget.StandaloneWindows64)
            return "standalonewindows64";
        if (t == BuildTarget.StandaloneOSX)
            return "standaloneosx";
        if (t == BuildTarget.StandaloneLinux64)
            return "standalonelinux64";
        if (t == BuildTarget.Android)
            return "android";
        if (t == BuildTarget.iOS)
            return "ios";
        if (t == BuildTarget.WebGL)
            return "webgl";

        return "unknown";
    }
}
