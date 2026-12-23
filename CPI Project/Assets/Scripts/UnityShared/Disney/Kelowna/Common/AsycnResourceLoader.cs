using System;
using System.Collections;
using UnityEngine;

namespace Disney.Kelowna.Common
{
	public static class AsycnResourceLoader<TAsset> where TAsset : class
	{
		public static AssetRequest<TAsset> Load(ref ContentManifest.AssetEntry entry, AssetLoadedHandler<TAsset> handler = null)
		{
			// Resolve() would load the whole asset at once to see whether it exists, and the game stands still meanwhile.
			// Unity finishes a request for a path that doesn't exist right away, without an asset.
			string resourcePath = ResourcePathResolver.GetOrientationPath(entry.Key);
			ResourceRequest resourceRequest = resourcePath != null ? Resources.LoadAsync(resourcePath, typeof(TAsset)) : null;
			if (resourceRequest == null || resourceRequest.isDone && resourceRequest.asset == null)
			{
				resourcePath = entry.Key;
				resourceRequest = Resources.LoadAsync(resourcePath, typeof(TAsset));
			}
			if (resourceRequest.isDone && resourceRequest.asset == null)
			{
				throw new ArgumentException("Asset could not be loaded. Is the key correct? Key = " + entry.Key + ", resolved path = " + resourcePath);
			}
			AsyncAssetResourceRequest<TAsset> asyncAssetResourceRequest = new AsyncAssetResourceRequest<TAsset>(entry.Key, resourceRequest);
			if (handler != null)
			{
				CoroutineRunner.StartPersistent(waitForLoadToFinish(entry.Key, asyncAssetResourceRequest, handler), typeof(AsycnResourceLoader<TAsset>), "waitForLoadToFinish");
			}
			return asyncAssetResourceRequest;
		}

		private static IEnumerator waitForLoadToFinish(string key, AssetRequest<TAsset> request, AssetLoadedHandler<TAsset> handler)
		{
			yield return request;
			handler(key, request.Asset);
		}
	}
}
