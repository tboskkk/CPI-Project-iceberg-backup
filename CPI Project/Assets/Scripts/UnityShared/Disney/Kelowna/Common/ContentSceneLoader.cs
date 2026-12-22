using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceProviders;
using UnityEngine.SceneManagement;

namespace Disney.Kelowna.Common
{
	public enum SceneRoute
	{
		Build,
		Addressables,
		Missing
	}

	// A scene load or unload, whichever way it is done. It behaves like the AsyncOperation it replaces: AllowSceneActivation
	// holds the scene back, IsDone turns true once the scene is active, and a coroutine can yield it. No Addressables type
	// appears in any public member, so assemblies without an Addressables reference (ReMix-Game) can use it.
	public sealed class ContentSceneOperation : CustomYieldInstruction
	{
		private enum Kind
		{
			Failed,
			Build,
			Load,
			Unload,
			Prepare
		}

		private readonly Kind kind;
		private readonly AsyncOperation buildOperation;
		private AsyncOperationHandle<SceneInstance> handle;
		private bool allowActivation;
		private bool loaded;
		private bool activated;
		private bool failed;
		private bool prepareDone;
		private AsyncOperationHandle prepare;
		private string error;
		private Action onFailure;

		public override bool keepWaiting
		{
			get
			{
				return !IsDone;
			}
		}

		public bool Failed
		{
			get
			{
				return kind == Kind.Failed || failed || (kind == Kind.Unload && handle.IsValid() && handle.Status == AsyncOperationStatus.Failed);
			}
		}

		public string Error
		{
			get
			{
				return error;
			}
		}

		public bool IsDone
		{
			get
			{
				switch (kind)
				{
				case Kind.Failed:
					return true;
				case Kind.Build:
					return buildOperation.isDone;
				case Kind.Load:
					return failed || activated;
				case Kind.Prepare:
					return prepareDone;
				default:
					return !handle.IsValid() || handle.IsDone;
				}
			}
		}

		// True while content is still being fetched from the CDN (Addressables scenes only).
		public bool IsDownloading
		{
			get
			{
				if (kind == Kind.Prepare)
				{
					if (prepareDone || !prepare.IsValid())
					{
						return false;
					}
					DownloadStatus prepareStatus = prepare.GetDownloadStatus();
					return prepareStatus.TotalBytes > 0 && prepareStatus.DownloadedBytes < prepareStatus.TotalBytes;
				}
				if (kind != Kind.Load || failed || loaded || !handle.IsValid())
				{
					return false;
				}
				DownloadStatus status = handle.GetDownloadStatus();
				return status.TotalBytes > 0 && status.DownloadedBytes < status.TotalBytes;
			}
		}

		// Download progress while downloading, then load progress, like AsyncOperation.progress (held at 0.9 until the scene is allowed to activate).
		public float Progress
		{
			get
			{
				switch (kind)
				{
				case Kind.Failed:
					return 0f;
				case Kind.Build:
					return buildOperation.progress;
				case Kind.Prepare:
					return prepareDone ? 1f : (prepare.IsValid() ? prepare.GetDownloadStatus().Percent : 0f);
				case Kind.Load:
					if (failed)
					{
						return 0f;
					}
					if (activated)
					{
						return 1f;
					}
					if (IsDownloading)
					{
						return handle.GetDownloadStatus().Percent;
					}
					return loaded ? 0.9f : Mathf.Min(handle.IsValid() ? handle.PercentComplete : 0f, 0.9f);
				default:
					return handle.IsValid() ? handle.PercentComplete : 1f;
				}
			}
		}

		public bool AllowSceneActivation
		{
			get
			{
				return kind == Kind.Build ? buildOperation.allowSceneActivation : allowActivation;
			}
			set
			{
				if (kind == Kind.Build)
				{
					buildOperation.allowSceneActivation = value;
				}
				allowActivation = value;
				TryActivate();
			}
		}

		private ContentSceneOperation(Kind kind, AsyncOperation buildOperation)
		{
			this.kind = kind;
			this.buildOperation = buildOperation;
		}

		public static ContentSceneOperation Failing(string error)
		{
			ContentSceneOperation operation = new ContentSceneOperation(Kind.Failed, null);
			operation.error = error;
			return operation;
		}

		internal static ContentSceneOperation ForBuild(AsyncOperation operation)
		{
			return new ContentSceneOperation(Kind.Build, operation);
		}

		internal static ContentSceneOperation ForLoad(AsyncOperationHandle<SceneInstance> handle, bool allowActivation, Action onFailure)
		{
			ContentSceneOperation operation = new ContentSceneOperation(Kind.Load, null);
			operation.handle = handle;
			operation.allowActivation = allowActivation;
			operation.onFailure = onFailure;
			handle.Completed += operation.OnLoaded;
			return operation;
		}

		// Nothing to download (an in-build scene): already finished, not failed.
		internal static ContentSceneOperation Completed()
		{
			ContentSceneOperation operation = new ContentSceneOperation(Kind.Prepare, null);
			operation.prepareDone = true;
			return operation;
		}

		// A download of a scene's bundles with no load: done when they are cached, failed when they can't be fetched.
		internal static ContentSceneOperation ForPrepare(AsyncOperationHandle download)
		{
			ContentSceneOperation operation = new ContentSceneOperation(Kind.Prepare, null);
			operation.prepare = download;
			download.Completed += operation.OnPrepared;
			return operation;
		}

		private void OnPrepared(AsyncOperationHandle done)
		{
			prepareDone = true;
			if (done.Status != AsyncOperationStatus.Succeeded)
			{
				failed = true;
				error = done.OperationException != null ? done.OperationException.Message : "the content could not be downloaded";
			}
			if (done.IsValid())
			{
				Addressables.Release(done);
			}
		}

		internal static ContentSceneOperation ForUnload(AsyncOperationHandle<SceneInstance> handle)
		{
			ContentSceneOperation operation = new ContentSceneOperation(Kind.Unload, null);
			operation.handle = handle;
			return operation;
		}

		private void OnLoaded(AsyncOperationHandle<SceneInstance> done)
		{
			if (done.Status != AsyncOperationStatus.Succeeded)
			{
				failed = true;
				error = done.OperationException != null ? done.OperationException.Message : "the scene could not be loaded";
				if (onFailure != null)
				{
					onFailure();
				}
				if (done.IsValid())
				{
					Addressables.Release(done);
				}
				return;
			}
			loaded = true;
			TryActivate();
		}

		private void TryActivate()
		{
			if (kind != Kind.Load || !loaded || !allowActivation || activated || failed)
			{
				return;
			}
			loaded = false;
			AsyncOperation activation = handle.Result.ActivateAsync();
			activation.completed += delegate
			{
				activated = true;
			};
		}
	}

	// Loads scenes by name: through SceneManager when the scene is in Build Settings, through Addressables (by address,
	// downloading what is missing) when it is not.
	public static class ContentSceneLoader
	{
		private static readonly Dictionary<string, AsyncOperationHandle<SceneInstance>> kept = new Dictionary<string, AsyncOperationHandle<SceneInstance>>(StringComparer.OrdinalIgnoreCase);

		public static SceneRoute RouteFor(bool inBuild, string address)
		{
			if (inBuild)
			{
				return SceneRoute.Build;
			}
			return address != null ? SceneRoute.Addressables : SceneRoute.Missing;
		}

		// A seam for the editor checks (public: they live in another assembly): the editor outside Play mode can't say which scenes a player would have.
		public static Func<string, bool> InBuildCheck = Application.CanStreamedLevelBeLoaded;

		public static bool IsInBuild(string sceneName)
		{
			return InBuildCheck(sceneName);
		}

		// The Addressables key of the scene with this file name, or null when there is none or more than one (a guess could load
		// the wrong scene). The same key listed by several catalogs counts once. The event cutscene and decoration data name
		// scenes by project path instead: only the file name of those is used, since the folder may have been renamed since.
		public static string PickAddress(string sceneName, IEnumerable<string> keys)
		{
			if (string.IsNullOrEmpty(sceneName) || keys == null)
			{
				return null;
			}
			if (sceneName.EndsWith(".unity", StringComparison.OrdinalIgnoreCase))
			{
				sceneName = Path.GetFileNameWithoutExtension(sceneName);
			}
			string match = null;
			bool ambiguous = false;
			foreach (string key in keys)
			{
				if (key == null || !key.EndsWith(".unity", StringComparison.OrdinalIgnoreCase) || !string.Equals(Path.GetFileNameWithoutExtension(key), sceneName, StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
				if (match == null)
				{
					match = key;
				}
				else if (!string.Equals(match, key, StringComparison.OrdinalIgnoreCase))
				{
					ambiguous = true;
				}
			}
			if (ambiguous)
			{
				Debug.LogWarning("More than one scene is named " + sceneName + " in the content catalogs; not loading either.");
				return null;
			}
			return match;
		}

		public static string AddressFor(string sceneName)
		{
			List<string> keys = new List<string>();
			foreach (var locator in Addressables.ResourceLocators)
			{
				foreach (object key in locator.Keys)
				{
					string text = key as string;
					if (text != null)
					{
						keys.Add(text);
					}
				}
			}
			return PickAddress(sceneName, keys);
		}

		public static ContentSceneOperation LoadAsync(string sceneName, LoadSceneMode mode, bool allowActivation = true)
		{
			if (string.IsNullOrEmpty(sceneName))
			{
				return ContentSceneOperation.Failing("no scene name");
			}
			bool inBuild = IsInBuild(sceneName);
			string address = inBuild ? null : AddressFor(sceneName);
			switch (RouteFor(inBuild, address))
			{
			case SceneRoute.Build:
			{
				AsyncOperation operation = SceneManager.LoadSceneAsync(sceneName, mode);
				if (operation == null)
				{
					return ContentSceneOperation.Failing("could not start loading " + sceneName);
				}
				operation.allowSceneActivation = allowActivation;
				return ContentSceneOperation.ForBuild(operation);
			}
			case SceneRoute.Addressables:
			{
				if (Addressables.InternalIdTransformFunc == null)
				{
					RemoteCatalogRedirect.Install();
				}
				AsyncOperationHandle<SceneInstance> handle = Addressables.LoadSceneAsync(address, mode, false);
				kept[sceneName] = handle;
				return ContentSceneOperation.ForLoad(handle, allowActivation, delegate
				{
					kept.Remove(sceneName);
				});
			}
			default:
				return ContentSceneOperation.Failing("scene " + sceneName + " is not in the build and not in any content catalog");
			}
		}

		// For call sites that can't wait (a button handler): a scene in Build Settings loads synchronously, as before. A scene that
		// is only in the content catalogs can't, so it loads asynchronously and activates when ready.
		public static void Load(string sceneName, LoadSceneMode mode = LoadSceneMode.Single)
		{
			if (IsInBuild(sceneName))
			{
				SceneManager.LoadScene(sceneName, mode);
				return;
			}
			Debug.LogWarning("Scene " + sceneName + " is not in the build; loading it asynchronously.");
			LoadAsync(sceneName, mode);
		}

		public const string DownloadFailedText = "Couldn't download content";

		public static string FeedbackText(float progress, bool failed)
		{
			if (failed)
			{
				return DownloadFailedText;
			}
			return "Downloading " + (int)(Mathf.Clamp01(progress) * 100f) + "%";
		}

		// For a button handler that starts a scene which may have to be downloaded (the classic minigames): a scene in Build
		// Settings loads exactly like Load; others load asynchronously with a download progress overlay, and a failed download
		// shows a popup and leaves the current scene where it is.
		public static ContentSceneOperation LoadWithFeedback(string sceneName, LoadSceneMode mode = LoadSceneMode.Single)
		{
			if (!string.IsNullOrEmpty(sceneName) && IsInBuild(sceneName))
			{
				SceneManager.LoadScene(sceneName, mode);
				return ContentSceneOperation.Completed();
			}
			ContentSceneOperation operation = LoadAsync(sceneName, mode);
			ContentLoadFeedback.Watch(operation);
			return operation;
		}

		// Downloads what a scene needs without loading it. A scene in Build Settings needs nothing. A scene that is in no
		// catalog fails, naming the scene.
		public static ContentSceneOperation PrepareAsync(string sceneName)
		{
			if (string.IsNullOrEmpty(sceneName))
			{
				return ContentSceneOperation.Failing("no scene name");
			}
			if (IsInBuild(sceneName))
			{
				return ContentSceneOperation.Completed();
			}
			string address = AddressFor(sceneName);
			if (RouteFor(false, address) != SceneRoute.Addressables)
			{
				return ContentSceneOperation.Failing("scene " + sceneName + " is not in the build and not in any content catalog");
			}
			if (Addressables.InternalIdTransformFunc == null)
			{
				RemoteCatalogRedirect.Install();
			}
			return ContentSceneOperation.ForPrepare(Addressables.DownloadDependenciesAsync(address));
		}

		public static ContentSceneOperation UnloadAsync(string sceneName)
		{
			AsyncOperationHandle<SceneInstance> handle;
			if (!string.IsNullOrEmpty(sceneName) && kept.TryGetValue(sceneName, out handle))
			{
				kept.Remove(sceneName);
				if (handle.IsValid())
				{
					return ContentSceneOperation.ForUnload(Addressables.UnloadSceneAsync(handle, true));
				}
			}
			AsyncOperation operation = !string.IsNullOrEmpty(sceneName) && SceneManager.GetSceneByName(sceneName).isLoaded ? SceneManager.UnloadSceneAsync(sceneName) : null;
			return operation == null ? ContentSceneOperation.Failing("scene " + sceneName + " is not loaded") : ContentSceneOperation.ForBuild(operation);
		}
	}
}
