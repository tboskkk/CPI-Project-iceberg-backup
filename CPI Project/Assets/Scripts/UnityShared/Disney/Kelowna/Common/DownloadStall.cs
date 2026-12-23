using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

namespace Disney.Kelowna.Common
{
	// Tells a download that has stopped from one that is slow: it has stopped when nothing moved for LimitSeconds. A pack
	// that waits its turn behind others (Addressables fetches a few at a time) counts as moving while those move.
	public sealed class DownloadStall
	{
		public const float LimitSeconds = 30f;

		// A browser tab in the background runs almost no frames: one long frame must not count as a long wait.
		private const float LongestFrame = 0.25f;

		private float progress = -1f;
		private ulong queueBytes;
		private float still;

		public bool Moved { get; private set; }

		// Call once a frame. True: the download has stopped.
		public bool Tick(float newProgress, bool queued, ulong newQueueBytes, float deltaTime)
		{
			// A retry starts again at 0, which is no progress; what it then receives is.
			Moved = newProgress > progress || (queued && newQueueBytes != queueBytes);
			progress = newProgress;
			queueBytes = newQueueBytes;
			still = Moved ? 0f : still + Mathf.Min(deltaTime, LongestFrame);
			return still > LimitSeconds;
		}

		public bool Tick(ContentSceneOperation operation)
		{
			bool queued;
			ulong bytes;
			DownloadQueue.Read(out queued, out bytes);
			return Tick(operation.Progress, queued, bytes, Time.unscaledDeltaTime);
		}
	}

	// The pack downloads Addressables has made and not finished.
	public static class DownloadQueue
	{
		private static readonly List<UnityWebRequest> requests = new List<UnityWebRequest>();

		public static void Add(UnityWebRequest request)
		{
			requests.Add(request);
		}

		// queued: at least one hasn't been sent yet. bytes: what the unfinished ones have received.
		public static void Read(out bool queued, out ulong bytes)
		{
			queued = false;
			bytes = 0;
			for (int i = requests.Count - 1; i >= 0; i--)
			{
				try
				{
					if (requests[i].isDone)
					{
						requests.RemoveAt(i);
						continue;
					}
					queued |= requests[i].isModifiable;
					bytes += requests[i].downloadedBytes;
				}
				catch (Exception)
				{
					// Addressables disposes a request when it is done with it.
					requests.RemoveAt(i);
				}
			}
		}
	}
}
