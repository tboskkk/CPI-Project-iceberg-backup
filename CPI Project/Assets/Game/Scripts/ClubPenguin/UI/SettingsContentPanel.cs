using Disney.Kelowna.Common;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace ClubPenguin.UI
{
	// The two content actions in the settings screen of an Online build: download everything that isn't downloaded yet (with its
	// size) and clear what was downloaded. Built in code under the settings screen, no prefab edit.
	public class SettingsContentPanel : MonoBehaviour
	{
		public const string DownloadAllFormat = "Download all content ({0} MB)";
		public const string ClearText = "Clear downloaded content";

		private Text downloadText;
		private GameObject downloadButton;
		private IContentDownload download;
		private bool busy;

		// Whole megabytes, rounded up; null when there is nothing to download.
		public static string DownloadLabel(long bytes)
		{
			if (bytes <= 0)
			{
				return null;
			}
			return string.Format(DownloadAllFormat, Mathf.Max(1, Mathf.CeilToInt(bytes / 1048576f)));
		}

		public static SettingsContentPanel Create(Transform parent)
		{
			RectTransform rect = ContentUpdateOverlay.NewRect("ContentPanel", parent, new Vector2(0.02f, 0.02f), new Vector2(0.36f, 0.2f), Vector2.zero, Vector2.zero);
			SettingsContentPanel panel = rect.gameObject.AddComponent<SettingsContentPanel>();
			panel.downloadText = ContentUpdateOverlay.NewButton(rect, string.Format(DownloadAllFormat, 0), new Vector2(0f, 0.52f), new Vector2(1f, 1f), panel.onDownloadClicked);
			panel.downloadButton = panel.downloadText.transform.parent.gameObject;
			ContentUpdateOverlay.NewButton(rect, ClearText, new Vector2(0f, 0f), new Vector2(1f, 0.48f), panel.onClearClicked);
			panel.downloadButton.SetActive(false);
			return panel;
		}

		public void SetVisible(bool visible)
		{
			gameObject.SetActive(visible);
		}

		private void OnEnable()
		{
			if (download != null && !download.IsDone)
			{
				StartCoroutine(track());
				return;
			}
			busy = false;
			StartCoroutine(refresh());
		}

		private IEnumerator refresh()
		{
			long bytes = 0L;
			yield return ContentPacks.SizeOf(ContentPacks.AllPackLabels(), size => bytes = size);
			string label = DownloadLabel(bytes);
			downloadButton.SetActive(label != null);
			if (label != null)
			{
				downloadText.text = label;
			}
		}

		private void onDownloadClicked()
		{
			if (busy)
			{
				return;
			}
			busy = true;
			download = ContentPacks.Download(ContentPacks.AllPackLabels());
			StartCoroutine(track());
		}

		private IEnumerator track()
		{
			while (!download.IsDone)
			{
				downloadText.text = "Downloading... " + Mathf.RoundToInt(download.Progress * 100f) + "%";
				yield return null;
			}
			bool failed = download.Failed;
			busy = false;
			if (failed)
			{
				downloadText.text = ContentNoticePopup.DownloadFailedText;
				yield break;
			}
			yield return refresh();
		}

		private void onClearClicked()
		{
			if (busy)
			{
				return;
			}
			busy = true;
			StartCoroutine(clear());
		}

		private IEnumerator clear()
		{
			yield return ContentPacks.ClearDownloaded();
			busy = false;
			yield return refresh();
		}
	}
}
