using UnityEngine;

namespace Disney.Kelowna.Common
{
	public class AsyncAssetResourceRequest<TAsset> : AbstractAsyncAssetRequest<TAsset, ResourceRequest> where TAsset : class
	{
		private readonly string fallbackPath;

		// Asking before the request is finished loads the asset at once, so that also has to try the fallback.
		public override TAsset Asset
		{
			get
			{
				Object asset = base.Request.asset;
				if (asset == null && fallbackPath != null)
				{
					asset = Resources.Load(fallbackPath, typeof(TAsset));
				}
				return (TAsset)(object)asset;
			}
		}

		// If the request finds nothing, fallbackPath is loaded instead. Unity only says so a little later, and until the
		// second request is done this one isn't finished either.
		public AsyncAssetResourceRequest(string key, ResourceRequest request, string fallbackPath = null)
			: base(key, request)
		{
			this.fallbackPath = fallbackPath;
			if (fallbackPath != null)
			{
				request.completed += delegate
				{
					if (request.asset == null)
					{
						base.Request = Resources.LoadAsync(fallbackPath, typeof(TAsset));
					}
				};
			}
		}
	}
}
