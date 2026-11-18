using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.Networking;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceLocations;

namespace Disney.Kelowna.Common
{
	// What the server says an Online client must have before play: <cdnRoot>/<content id>/iceberg.json = {"required": ["pack:x"]}.
	// It is operator-edited and fetched over the network, so anything unreadable means "no required packs".
	public static class IcebergRequiredPacks
	{
		[Serializable]
		private class RequiredFile
		{
			public string[] required;
		}

		public const int MaxBytes = 64 * 1024;
		public const int MaxPacks = 200;
		public static readonly Regex PackLabel = new Regex("^pack:[a-z0-9][a-z0-9-]{0,39}$");

		public static string[] Parse(string json)
		{
			if (string.IsNullOrEmpty(json) || json.Length > MaxBytes)
			{
				return new string[0];
			}
			try
			{
				RequiredFile file = JsonUtility.FromJson<RequiredFile>(json);
				if (file == null || file.required == null)
				{
					return new string[0];
				}
				return file.required.Where(label => label != null && PackLabel.IsMatch(label)).Distinct().Take(MaxPacks).ToArray();
			}
			catch (Exception)
			{
				return new string[0];
			}
		}
	}

	public interface IContentDownload
	{
		bool IsDone { get; }

		bool Failed { get; }

		float Progress { get; }

		long TotalBytes { get; }
	}

	// The launch step's state: download, and when it fails let the player Retry or Continue. Nothing restarts or gives
	// up by itself. Drive it from a coroutine: Begin once, then Tick every frame.
	public sealed class ContentUpdateFlow
	{
		public enum State
		{
			Idle,
			Downloading,
			AwaitingChoice,
			Done
		}

		private readonly Func<IContentDownload> start;
		private IContentDownload download;

		public State Current { get; private set; }

		// True when the player chose to play with what is cached after a failed download.
		public bool Continued { get; private set; }

		public IContentDownload Download
		{
			get
			{
				return download;
			}
		}

		public ContentUpdateFlow(Func<IContentDownload> start)
		{
			this.start = start;
		}

		public void Begin()
		{
			if (Current == State.Idle)
			{
				Restart();
			}
		}

		public void Tick()
		{
			if (Current == State.Downloading && download.IsDone)
			{
				Current = download.Failed ? State.AwaitingChoice : State.Done;
			}
		}

		public void Retry()
		{
			if (Current == State.AwaitingChoice)
			{
				Restart();
			}
		}

		public void Continue()
		{
			if (Current == State.AwaitingChoice)
			{
				Continued = true;
				Current = State.Done;
			}
		}

		private void Restart()
		{
			download = start();
			Current = State.Downloading;
		}
	}

	// Required packs, their sizes and downloads, and the two settings actions. Everything that touches Addressables stays
	// in here: the public surface has no Addressables types.
	public static class ContentPacks
	{
		private sealed class AddressablesDownload : IContentDownload
		{
			private readonly AsyncOperationHandle handle;
			private bool done;
			private bool failed;
			private long totalBytes;

			public bool IsDone
			{
				get
				{
					return done;
				}
			}

			public bool Failed
			{
				get
				{
					return failed;
				}
			}

			public long TotalBytes
			{
				get
				{
					return totalBytes;
				}
			}

			public float Progress
			{
				get
				{
					if (done)
					{
						return failed ? 0f : 1f;
					}
					return handle.IsValid() ? handle.GetDownloadStatus().Percent : 0f;
				}
			}

			public AddressablesDownload(IList<string> labels)
			{
				handle = Addressables.DownloadDependenciesAsync(labels, Addressables.MergeMode.Union, false);
				if (handle.IsValid() && !handle.IsDone)
				{
					totalBytes = handle.GetDownloadStatus().TotalBytes;
				}
				handle.Completed += OnCompleted;
			}

			private void OnCompleted(AsyncOperationHandle finished)
			{
				failed = finished.Status != AsyncOperationStatus.Succeeded;
				done = true;
				Addressables.Release(finished);
			}
		}

		// The pack labels the iceberg server requires for this client's content (none when it says nothing, can't be read, or this
		// is an Offline build).
		public static IEnumerator FetchRequired(Action<string[]> done)
		{
			string url = RemoteCatalogRedirect.ContentUrl("iceberg.json");
			if (url == null)
			{
				done(new string[0]);
				yield break;
			}
			string[] result = new string[0];
			using (UnityWebRequest request = UnityWebRequest.Get(url))
			{
				request.timeout = 10;
				yield return request.SendWebRequest();
				if (request.result == UnityWebRequest.Result.Success && request.downloadHandler != null && request.downloadHandler.data != null && request.downloadHandler.data.Length <= IcebergRequiredPacks.MaxBytes)
				{
					result = IcebergRequiredPacks.Parse(request.downloadHandler.text);
				}
			}
			done(result);
		}

		// Bytes still to download for these packs. Labels the catalogs don't know are dropped first, so a pack the operator
		// listed but this build lacks can't fail the step. 0 when the size can't be worked out.
		public static IEnumerator SizeOf(string[] labels, Action<long> done)
		{
			List<string> known = Known(labels);
			if (known.Count == 0)
			{
				done(0L);
				yield break;
			}
			AsyncOperationHandle<long> size = Addressables.GetDownloadSizeAsync((IEnumerable)known);
			yield return size;
			done(size.Status == AsyncOperationStatus.Succeeded ? size.Result : 0L);
			Addressables.Release(size);
		}

		public static IContentDownload Download(string[] labels)
		{
			return new AddressablesDownload(Known(labels));
		}

		// Every pack:<area> label in the loaded catalogs.
		public static string[] AllPackLabels()
		{
			HashSet<string> labels = new HashSet<string>();
			foreach (var locator in Addressables.ResourceLocators)
			{
				foreach (object key in locator.Keys)
				{
					string text = key as string;
					if (text != null && IcebergRequiredPacks.PackLabel.IsMatch(text))
					{
						labels.Add(text);
					}
				}
			}
			return labels.OrderBy(label => label, StringComparer.Ordinal).ToArray();
		}

		// Removes the downloaded copies of every pack (the settings "Clear downloaded content").
		public static IEnumerator ClearDownloaded()
		{
			string[] labels = AllPackLabels();
			if (labels.Length == 0)
			{
				yield break;
			}
			yield return Addressables.ClearDependencyCacheAsync((IEnumerable)labels, true);
		}

		private static List<string> Known(string[] labels)
		{
			List<string> known = new List<string>();
			if (labels == null)
			{
				return known;
			}
			foreach (string label in labels)
			{
				foreach (var locator in Addressables.ResourceLocators)
				{
					IList<IResourceLocation> locations;
					if (locator.Locate(label, null, out locations) && locations != null && locations.Count > 0)
					{
						known.Add(label);
						break;
					}
				}
			}
			return known;
		}
	}
}
