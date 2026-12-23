using System;
using System.IO;
using System.Text.RegularExpressions;
using Disney.Kelowna.Common.Manifest;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace Disney.Kelowna.Common
{
	// The client's Addressables remote catalog is built against a placeholder host
	// (https://cdn.invalid/<BuildTarget>) so no server address is baked in. When the
	// server's directory row names a content release, requests to the placeholder go
	// to <server CDN root>/<release id>/<BuildTarget>/... instead. With no release the
	// placeholder is left alone, the catalog request fails, and the embedded catalog
	// is used, exactly as before the remote catalog existed. Addressables would still
	// load a catalog cached from an earlier release when the request fails, so with no
	// release the cached catalogs are removed first (ClearCachedCatalogs): a release the
	// server withdraws stops being used on the clients that already loaded it.
	public static class RemoteCatalogRedirect
	{
		public const string PlaceholderHost = "https://cdn.invalid";

		// A content release that adds new content keys carries their manifest entries as this TextAsset.
		public const string ManifestDeltaAddress = "cdn/contentmanifest-delta";

		private static readonly Regex releaseIdPattern = new Regex("^[A-Za-z0-9][A-Za-z0-9._-]{0,39}$");

		// Online client versions have exactly four numbers (the server's base versions): 1.17.2.1.
		private static readonly Regex baseVersionPattern = new Regex("^(0|[1-9][0-9]{0,5})(\\.(0|[1-9][0-9]{0,5})){3}$");

		private static string cdnRoot;

		private static string baseRoot;

		private static string baseId;

		// The live content release the directory row names, if any.
		public static string ReleaseId { get; private set; }

		// What the placeholder host is rewritten to: the live release, else (Online builds only) the base content
		// client-<version>, else nothing.
		public static string ContentId
		{
			get
			{
				return ReleaseId ?? baseId;
			}
		}

		public static void SetRelease(string cdnRoot, string releaseId)
		{
			ReleaseId = null;
			RemoteCatalogRedirect.cdnRoot = null;
			if (!string.IsNullOrEmpty(cdnRoot) && !string.IsNullOrEmpty(releaseId) && releaseId != ContentManifestDirectory.EMBEDDED_CONTENT && releaseIdPattern.IsMatch(releaseId))
			{
				RemoteCatalogRedirect.cdnRoot = cdnRoot.TrimEnd('/');
				ReleaseId = releaseId;
			}
		}

		// An Online build always has its base content to fall back on. cdnRoot is "<origin>/cdn.disney.io"; an Offline
		// build, a bad root or a version that isn't an Online one (four numbers) gets no base.
		public static void UseBase(string cdnRoot, string clientVersion, bool online)
		{
			baseRoot = null;
			baseId = null;
			if (online && !string.IsNullOrEmpty(cdnRoot) && clientVersion != null && baseVersionPattern.IsMatch(clientVersion))
			{
				baseRoot = cdnRoot.TrimEnd('/');
				baseId = "client-" + clientVersion;
			}
		}

		// The CDN root when the directory URL isn't known: the iceberg origin the client already talks to. Null if the
		// configuration has none.
		public static string FallbackCdnRoot()
		{
			try
			{
				return ContentHelper.GetCdnUrl().TrimEnd('/') + "/cdn.disney.io";
			}
			catch (Exception e)
			{
				Debug.LogWarning("No CDN URL for the base content: " + e.Message);
				return null;
			}
		}

		// <cdnRoot>/<content id>/<file> for a file next to the catalog (iceberg.json), or null when there is no content id.
		public static string ContentUrl(string file)
		{
			if (ContentId == null || string.IsNullOrEmpty(file) || file.Contains("..") || file.Contains("/"))
			{
				return null;
			}
			return (ReleaseId != null ? cdnRoot : baseRoot) + "/" + ContentId + "/" + file;
		}

		// Removes the remote catalogs Addressables cached from earlier releases (catalog_*.bin, .json, .hash), unless a
		// release is named. Call it after SetRelease and before anything touches Addressables. Never throws: a file that
		// can't be removed leaves the stale catalog in use, which is no worse than not clearing.
		public static void ClearCachedCatalogs(string cacheDirectory)
		{
			if (ReleaseId != null || string.IsNullOrEmpty(cacheDirectory) || !Directory.Exists(cacheDirectory))
			{
				return;
			}
			try
			{
				foreach (string file in Directory.GetFiles(cacheDirectory, "catalog*"))
				{
					string extension = Path.GetExtension(file);
					if (extension != ".bin" && extension != ".json" && extension != ".hash")
					{
						continue;
					}
					try
					{
						File.Delete(file);
					}
					catch (Exception e)
					{
						Debug.LogWarning("Could not remove the cached catalog " + Path.GetFileName(file) + ": " + e.Message);
					}
				}
			}
			catch (Exception e)
			{
				Debug.LogWarning("Could not clear the cached catalogs: " + e.Message);
			}
		}

		public static void ClearCachedCatalogs()
		{
			ClearCachedCatalogs(Path.Combine(Application.persistentDataPath, "com.unity.addressables"));
		}

		public static string Transform(string internalId)
		{
			if (ContentId == null || internalId == null || !internalId.StartsWith(PlaceholderHost + "/", StringComparison.Ordinal))
			{
				return internalId;
			}
			return (ReleaseId != null ? cdnRoot : baseRoot) + "/" + ContentId + internalId.Substring(PlaceholderHost.Length);
		}

		// The CDN root is the manifest's cdnRoot, which is the directory URL minus
		// "/<hash>/ClientManifestDirectory.json". Null if the URL doesn't have that shape.
		public static string CdnRootFrom(string fullAssetUrl)
		{
			if (!Uri.TryCreate(fullAssetUrl, UriKind.Absolute, out var uri))
			{
				return null;
			}
			string path = uri.AbsolutePath.TrimEnd('/');
			int last = path.LastIndexOf('/');
			if (last <= 0)
			{
				return null;
			}
			int previous = path.LastIndexOf('/', last - 1);
			if (previous < 0)
			{
				return null;
			}
			return uri.GetLeftPart(UriPartial.Authority) + path.Substring(0, previous);
		}

		// The manifest with the release's new entries added. The base manifest's version and hash stay: the delta is
		// only a list of entries, so it must not overwrite them the way a full downloaded manifest does.
		public static ContentManifest MergeDelta(ContentManifest manifest, ContentManifest delta)
		{
			if (delta == null)
			{
				return manifest;
			}
			ContentManifest merged = ContentManifestUtility.Merge(manifest, delta);
			merged.BaseUri = manifest.BaseUri;
			merged.ContentVersion = manifest.ContentVersion;
			merged.ContentManifestHash = manifest.ContentManifestHash;
			return merged;
		}

		public static void Install()
		{
			Addressables.InternalIdTransformFunc = (location) => Transform(location.InternalId);
			Addressables.WebRequestOverride = DownloadQueue.Add;
		}
	}
}
