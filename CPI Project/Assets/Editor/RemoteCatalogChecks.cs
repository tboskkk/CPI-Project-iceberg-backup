using System;
using System.Collections.Generic;
using System.IO;
using Disney.Kelowna.Common;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEngine;

// Headless checks for the remote catalog setup (the project has no test framework package):
//   Unity -batchmode -nographics -projectPath <proj> -executeMethod RemoteCatalogChecks.Run -logFile <log>
// Exits 0 if every check passes, 1 otherwise. Failures are logged as "CHECK FAILED: ...".
public static class RemoteCatalogChecks
{
    private static int failures;

    private static void Check(bool ok, string what)
    {
        Debug.Log((ok ? "CHECK OK: " : "CHECK FAILED: ") + what);
        if (!ok) failures++;
    }

    public static void Run()
    {
        try
        {
            Redirect();
            BaseFallback();
            BuildConfiguration();
            ClientInfoStamp();
            ManifestCompletesOnce();
            StaleCatalogCache();
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            failures++;
        }
        Debug.Log("CHECKS DONE failures=" + failures);
        if (Application.isBatchMode) EditorApplication.Exit(failures == 0 ? 0 : 1);
    }

    // Addressables loads a cached remote catalog at startup even when the remote host can't be reached, so a
    // withdrawn release would outlive its row. Cached catalogs go unless the row names a release.
    private static void StaleCatalogCache()
    {
        string dir = Path.Combine(Path.GetTempPath(), "catalog-cache-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string[] catalogs = { "catalog_1.17.0.bin", "catalog_1.17.0.hash", "catalog_1.16.1.1.json" };
            foreach (string name in catalogs) File.WriteAllText(Path.Combine(dir, name), "x");
            File.WriteAllText(Path.Combine(dir, "other.txt"), "keep");
            RemoteCatalogRedirect.SetRelease("https://h.example/cdn.disney.io", "r1");
            RemoteCatalogRedirect.ClearCachedCatalogs(dir);
            Check(Array.TrueForAll(catalogs, name => File.Exists(Path.Combine(dir, name))), "a named release keeps the cached catalogs");
            RemoteCatalogRedirect.SetRelease("https://h.example/cdn.disney.io", "embedded");
            RemoteCatalogRedirect.ClearCachedCatalogs(dir);
            Check(Array.TrueForAll(catalogs, name => !File.Exists(Path.Combine(dir, name))), "no release: every cached catalog (.bin, .hash, .json) is removed");
            Check(File.Exists(Path.Combine(dir, "other.txt")), "no release: other files in the cache folder are left alone");
            RemoteCatalogRedirect.ClearCachedCatalogs(Path.Combine(dir, "missing"));
            Check(true, "a missing cache folder is not an error");
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
    private static void ClientInfoStamp()
    {
        ClientInfo info = ScriptableObject.CreateInstance<ClientInfo>();
        info.ClientVersion = "1.15.0";
        info.BuildVersion = "1.15.0";
        info.Platform = "standalonewindows64";
        GenerateAddressables.StampClientInfo(new SerializedObject(info), "standalonelinux64", "1.17.0", "offline");
        Check(info.ClientVersion == "1.17.0" && info.BuildVersion == "1.17.0", "client info version follows the project's bundle version");
        Check(info.Platform == "standalonelinux64", "client info platform is set");
        UnityEngine.Object.DestroyImmediate(info);
    }

    // The 10 s manifest timeout and a slow release load can both finish: the game must be told only once.
    private static void ManifestCompletesOnce()
    {
        int calls = 0;
        Disney.Kelowna.Common.Manifest.InitializeManifestDefinitionCommand command = new Disney.Kelowna.Common.Manifest.InitializeManifestDefinitionCommand(null, (manifest, prereq, upgrade, available) => calls++);
        System.Reflection.MethodInfo complete = typeof(Disney.Kelowna.Common.Manifest.InitializeManifestDefinitionCommand).GetMethod("onInitializeComplete", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        complete.Invoke(command, new object[] { new ContentManifest(), false });
        complete.Invoke(command, new object[] { new ContentManifest(), false });
        Check(calls == 1, "a second completion (late release load after the timeout) doesn't call the game again (calls=" + calls + ")");
    }

    // An Online build always reaches its base content: with no live release the placeholder host is rewritten to the base id
    // (client-<version>). An Offline build with no release is left exactly as before.
    private static void BaseFallback()
    {
        const string root = "https://h.example/cdn.disney.io";
        const string version = "1.17.2.1";
        string bundle = "https://cdn.invalid/StandaloneLinux64/a.bundle";
        RemoteCatalogRedirect.UseBase(null, null, false);
        RemoteCatalogRedirect.SetRelease(null, null);

        RemoteCatalogRedirect.UseBase(root, version, true);
        Check(RemoteCatalogRedirect.Transform(bundle) == root + "/client-1.17.2.1/StandaloneLinux64/a.bundle", "Online build, no release: the placeholder goes to the base id");
        Check(RemoteCatalogRedirect.ReleaseId == null && RemoteCatalogRedirect.ContentId == "client-1.17.2.1", "the base id is the content id, not a release");
        Check(RemoteCatalogRedirect.ContentUrl("iceberg.json") == root + "/client-1.17.2.1/iceberg.json", "iceberg.json comes from the base id");
        Check(RemoteCatalogRedirect.ContentUrl("") == null && RemoteCatalogRedirect.ContentUrl(null) == null && RemoteCatalogRedirect.ContentUrl("../x") == null, "a bad file name has no URL");

        RemoteCatalogRedirect.SetRelease("https://other.example/cdn.disney.io", "r1");
        Check(RemoteCatalogRedirect.Transform(bundle) == "https://other.example/cdn.disney.io/r1/StandaloneLinux64/a.bundle" && RemoteCatalogRedirect.ContentId == "r1" && RemoteCatalogRedirect.ReleaseId == "r1", "a live release wins over the base");
        foreach (string none in new[] { "embedded", null, "" })
        {
            RemoteCatalogRedirect.SetRelease(root, none);
            Check(RemoteCatalogRedirect.ReleaseId == null && RemoteCatalogRedirect.Transform(bundle) == root + "/client-1.17.2.1/StandaloneLinux64/a.bundle", "a withdrawn release (" + (none ?? "null") + ") falls back to the base");
        }

        string dir = Path.Combine(Path.GetTempPath(), "catalog-cache-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "catalog_r1.bin"), "x");
            File.WriteAllText(Path.Combine(dir, "catalog_r1.hash"), "x");
            RemoteCatalogRedirect.ClearCachedCatalogs(dir);
            Check(!File.Exists(Path.Combine(dir, "catalog_r1.bin")) && !File.Exists(Path.Combine(dir, "catalog_r1.hash")), "an Online build with only a base still drops cached release catalogs");
        }
        finally
        {
            Directory.Delete(dir, true);
        }

        RemoteCatalogRedirect.UseBase(root, version, false);
        Check(RemoteCatalogRedirect.Transform(bundle) == bundle && RemoteCatalogRedirect.ContentId == null && RemoteCatalogRedirect.ContentUrl("iceberg.json") == null, "Offline build, no release: nothing is rewritten and there is no content id");
        RemoteCatalogRedirect.SetRelease(root, "r1");
        Check(RemoteCatalogRedirect.Transform(bundle) == root + "/r1/StandaloneLinux64/a.bundle", "Offline build with a release still takes it");
        RemoteCatalogRedirect.SetRelease(null, null);

        foreach (string bad in new[] { "1.17", "1.17.2", "01.17.2.1", "1.17.2.1.5", "../x.1.1", "1.17.2.x", "", null })
        {
            RemoteCatalogRedirect.UseBase(root, bad, true);
            Check(RemoteCatalogRedirect.ContentId == null && RemoteCatalogRedirect.Transform(bundle) == bundle, "version " + (bad == null ? "null" : "\"" + bad + "\"") + " is not an Online version: no base");
        }
        RemoteCatalogRedirect.UseBase(null, version, true);
        Check(RemoteCatalogRedirect.ContentId == null, "no CDN root: no base");
        RemoteCatalogRedirect.UseBase(null, null, false);
    }

    private static void Redirect()
    {
        const string root = "https://h.example/cdn.disney.io";
        string hash = "https://cdn.invalid/Android/catalog_1.17.0.hash";
        RemoteCatalogRedirect.SetRelease(root, "rel1");
        Check(RemoteCatalogRedirect.Transform(hash) == root + "/rel1/Android/catalog_1.17.0.hash", "valid release id rewrites the placeholder host");
        Check(RemoteCatalogRedirect.Transform("https://other.example/x") == "https://other.example/x" && RemoteCatalogRedirect.Transform("Assets/a.bundle") == "Assets/a.bundle", "other ids pass through");
        Check(RemoteCatalogRedirect.Transform("https://cdn.invalid.evil.example/x") == "https://cdn.invalid.evil.example/x", "a host that merely starts with the placeholder isn't rewritten");
        foreach (string bad in new[] { "../x", "", null, "embedded", "a/b", new string('x', 41), "-x" })
        {
            RemoteCatalogRedirect.SetRelease(root, bad);
            Check(RemoteCatalogRedirect.ReleaseId == null && RemoteCatalogRedirect.Transform(hash) == hash, "release id " + (bad == null ? "null" : "\"" + bad + "\"") + " leaves everything unchanged");
        }
        RemoteCatalogRedirect.SetRelease(null, "rel1");
        Check(RemoteCatalogRedirect.Transform(hash) == hash, "no CDN root leaves everything unchanged");
        Check(RemoteCatalogRedirect.CdnRootFrom("https://h.example/cdn.disney.io/0123456789abcdef/ClientManifestDirectory.json?access_token=x") == "https://h.example/cdn.disney.io", "CDN root is the directory URL minus hash and file, query ignored");
        Check(RemoteCatalogRedirect.CdnRootFrom("http://h.example:8080/a/b/c/h2/ClientManifestDirectory.json") == "http://h.example:8080/a/b/c", "CDN root keeps port and a longer path");
        Check(RemoteCatalogRedirect.CdnRootFrom("not a url") == null && RemoteCatalogRedirect.CdnRootFrom("https://h.example/x.json") == null, "a URL without the expected shape gives no root");
        RemoteCatalogRedirect.SetRelease(null, null);
    }

    private static void BuildConfiguration()
    {
        AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.GetSettings(true);
        GenerateAddressables.ConfigureRemoteCatalog(settings);
        Check(settings.BuildRemoteCatalog, "remote catalog is on");
        Check(settings.profileSettings.GetValueByName(settings.activeProfileId, AddressableAssetSettings.kRemoteLoadPath) == "https://cdn.invalid/[BuildTarget]" && settings.RemoteCatalogLoadPath.GetName(settings) == AddressableAssetSettings.kRemoteLoadPath, "remote load path is the placeholder host");
        Check(settings.profileSettings.GetValueByName(settings.activeProfileId, AddressableAssetSettings.kRemoteBuildPath) == "ServerData/[BuildTarget]" && settings.RemoteCatalogBuildPath.GetName(settings) == AddressableAssetSettings.kRemoteBuildPath, "remote build path is ServerData/[BuildTarget]");
        Check(settings.CatalogRequestsTimeout == 5, "catalog request timeout is short");
        Check(settings.DisableCatalogUpdateOnStartup, "no catalog update is attempted at startup (only when a release is named)");
        int groups = 0, bad = 0, noSchemas = 0;
        List<string> noSchemaNames = new List<string>();
        foreach (AddressableAssetGroup group in settings.groups)
        {
            if (group == null) continue;
            if (group.Schemas.Count == 0) { noSchemas++; noSchemaNames.Add(group.Name); continue; }
            BundledAssetGroupSchema bundled = group.GetSchema<BundledAssetGroupSchema>();
            ContentUpdateGroupSchema update = group.GetSchema<ContentUpdateGroupSchema>();
            if (bundled != null && (bundled.UseAssetBundleCrc || bundled.UseAssetBundleCrcForCachedBundles)) bad++;
            if (update != null && !update.StaticContent) bad++;
            groups++;
        }
        Check(groups > 0 && bad == 0, "every group with schemas is static with CRC checks off (" + groups + " groups)");
        Debug.Log("INFO groups with no schemas: " + noSchemas + " [" + string.Join(", ", noSchemaNames) + "]");
    }
}
