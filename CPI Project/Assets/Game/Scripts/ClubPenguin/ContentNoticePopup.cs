using System;
using UnityEngine;
using UnityEngine.UI;

namespace ClubPenguin
{
	// A one-button message, built in code like the launch overlay (no prefab, no localisation tokens): used when content
	// couldn't be downloaded and the game has gone back to the previous room.
	public class ContentNoticePopup : MonoBehaviour
	{
		public const string DownloadFailedText = "Couldn't download content";
		public const string OkText = "OK";
		public const string RetryText = "Try again";

		private static GameObject current;

		// With retry there is a second button for it. closed runs when the player presses OK.
		public static void Show(string message, Action retry = null, Action closed = null)
		{
			if (current != null)
			{
				Destroy(current);
			}
			GameObject root = new GameObject("ContentNoticePopup");
			DontDestroyOnLoad(root);
			current = root;
			Canvas canvas = root.AddComponent<Canvas>();
			canvas.renderMode = RenderMode.ScreenSpaceOverlay;
			canvas.sortingOrder = short.MaxValue - 1;
			CanvasScaler scaler = root.AddComponent<CanvasScaler>();
			scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
			scaler.referenceResolution = new Vector2(1280f, 720f);
			scaler.matchWidthOrHeight = 0.5f;
			root.AddComponent<GraphicRaycaster>();

			RectTransform dim = ContentUpdateOverlay.NewRect("Dim", root.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
			dim.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.6f);
			RectTransform box = ContentUpdateOverlay.NewRect("Box", dim, new Vector2(0.3f, 0.35f), new Vector2(0.7f, 0.65f), Vector2.zero, Vector2.zero);
			box.gameObject.AddComponent<Image>().color = new Color(0.04f, 0.1f, 0.2f, 1f);
			ContentUpdateOverlay.NewText("Message", box, message, 32, new Vector2(0.05f, 0.4f), new Vector2(0.95f, 0.95f));
			ContentUpdateOverlay.NewButton(box, OkText, new Vector2(retry == null ? 0.3f : 0.08f, 0.08f), new Vector2(retry == null ? 0.7f : 0.47f, 0.34f), delegate
			{
				Destroy(root);
				if (closed != null) closed();
			});
			if (retry != null)
			{
				ContentUpdateOverlay.NewButton(box, RetryText, new Vector2(0.53f, 0.08f), new Vector2(0.92f, 0.34f), delegate
				{
					Destroy(root);
					retry();
				});
			}
		}
	}
}
