using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.SceneManagement;

namespace Disney.Kelowna.Common
{
	// The classic minigames load their art, sound and data by path, on the spot. Those live in a pack per game (pack:<area>), so
	// the pack is downloaded and its MinigameAssetList loaded before the game's first scene opens; after that the lookups are
	// immediate. What no list holds (shared screens, text) still comes from Resources.
	[NoAutoStaticsCleanup]
	public static class MinigameAssets
	{
		private static MinigameAssetList list;

		private static AsyncOperationHandle<MinigameAssetList> held;

		private static bool opening;

		public static string ListAddress(string area)
		{
			return "minigame-assets/" + area;
		}

		// Opens a game: downloads its pack with the usual progress strip (or failure notice), loads its assets, then its scene. A
		// second tap while one is opening does nothing.
		public static void Open(string area, string sceneName)
		{
			if (opening)
			{
				return;
			}
			if (Addressables.InternalIdTransformFunc == null)
			{
				RemoteCatalogRedirect.Install();
			}
			opening = true;
			AsyncOperationHandle download = Addressables.DownloadDependenciesAsync("pack:" + area, false);
			// Added before the operation below, which releases the handle when it completes.
			download.Completed += delegate(AsyncOperationHandle done)
			{
				if (done.Status != AsyncOperationStatus.Succeeded)
				{
					opening = false;
					Debug.LogError("Minigame pack " + area + " could not be downloaded: " + done.OperationException);
					return;
				}
				LoadList(area, sceneName);
			};
			ContentLoadFeedback.Watch(ContentSceneOperation.ForPrepare(download));
		}

		private static void LoadList(string area, string sceneName)
		{
			AsyncOperationHandle<MinigameAssetList> handle = Addressables.LoadAssetAsync<MinigameAssetList>(ListAddress(area));
			handle.Completed += delegate(AsyncOperationHandle<MinigameAssetList> done)
			{
				opening = false;
				if (done.Status != AsyncOperationStatus.Succeeded || done.Result == null)
				{
					Debug.LogError("Minigame assets of " + area + " could not be loaded: " + done.OperationException);
					Addressables.Release(done);
					ContentLoadFeedback.Watch(ContentSceneOperation.Failing("the assets of " + area + " could not be loaded"));
					return;
				}
				Release();
				held = done;
				list = done.Result;
				ContentSceneLoader.LoadWithFeedback(sceneName);
			};
		}

		// Lets go of the game's assets once the next scene has replaced the one still showing them.
		public static void ReleaseAfterSceneChange()
		{
			SceneManager.sceneLoaded -= OnSceneLoaded;
			SceneManager.sceneLoaded += OnSceneLoaded;
		}

		private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
		{
			if (mode == LoadSceneMode.Single)
			{
				Release();
			}
		}

		private static void Release()
		{
			SceneManager.sceneLoaded -= OnSceneLoaded;
			list = null;
			if (held.IsValid())
			{
				Addressables.Release(held);
			}
			held = default(AsyncOperationHandle<MinigameAssetList>);
		}

		public static UnityEngine.Object Load(string path)
		{
			return Load<UnityEngine.Object>(path);
		}

		public static T Load<T>(string path) where T : UnityEngine.Object
		{
			T found = list != null ? list.Find<T>(path) : null;
			return found != null ? found : Resources.Load<T>(path);
		}

		public static T[] LoadAll<T>(string path) where T : UnityEngine.Object
		{
			List<T> found = list != null ? list.FindAll<T>(path) : null;
			return found != null && found.Count > 0 ? found.ToArray() : Resources.LoadAll<T>(path);
		}
	}
}
