using Disney.Kelowna.Common;
using Disney.LaunchPadFramework;
using Disney.MobileNetwork;
using System;
using System.Collections;
using UnityEngine;

namespace ClubPenguin.SpecialEvents
{
	// Loads party assets without blocking. They are often in an online pack: an immediate load throws on WebGL and freezes
	// the game while the pack downloads everywhere else. A load that starts behind the loading screen holds it until it ends,
	// also when it fails or the owner is gone by then (nothing is delivered in that case). One that starts later, such as the
	// costume of a mascot who walks in, doesn't bring the screen back while the player is already playing.
	public sealed class ScheduledContentLoader
	{
		private readonly MonoBehaviour owner;

		public ScheduledContentLoader(MonoBehaviour owner)
		{
			this.owner = owner;
		}

		public void Load<TAsset>(TypedAssetContentKey<TAsset> key, Action<TAsset> onLoaded) where TAsset : class
		{
			bool holdsScreen = Service.Get<LoadingController>().IsLoading;
			if (holdsScreen)
			{
				Service.Get<LoadingController>().AddLoadingSystem(this);
			}
			// Persistent: a coroutine stopped by a zone change would never take its loading system away again.
			CoroutineRunner.StartPersistent(load(key, onLoaded, holdsScreen), this, "loadScheduledContent");
		}

		private IEnumerator load<TAsset>(TypedAssetContentKey<TAsset> key, Action<TAsset> onLoaded, bool holdsScreen) where TAsset : class
		{
			AssetRequest<TAsset> request = null;
			try
			{
				if (!Content.TryLoadAsync(out request, key))
				{
					Log.LogError(this, "Scheduled content is not in the manifest: " + key.Key);
				}
			}
			catch (Exception e)
			{
				Log.LogException(this, e);
			}
			while (request != null && !request.Finished && !request.Cancelled)
			{
				yield return null;
			}
			try
			{
				if (request != null && owner != null)
				{
					TAsset asset = request.Cancelled ? null : request.Asset;
					if (asset != null)
					{
						onLoaded(asset);
					}
					else
					{
						Log.LogError(this, "Scheduled content failed to load: " + key.Key);
					}
				}
			}
			catch (Exception e)
			{
				Log.LogException(this, e);
			}
			finally
			{
				if (holdsScreen)
				{
					Service.Get<LoadingController>().RemoveLoadingSystem(this);
				}
			}
		}
	}
}
