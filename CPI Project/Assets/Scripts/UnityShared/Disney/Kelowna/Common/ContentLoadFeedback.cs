using UnityEngine;

namespace Disney.Kelowna.Common
{
	// What a player sees while a scene started from a button handler downloads: a progress strip, and on failure a one-button
	// notice. Drawn with IMGUI so it needs no prefab, no canvas and no reference outside UnityShared (the classic minigame
	// assembly uses it). One watcher at a time: a second start replaces the first, so nothing is left over after a retry.
	internal sealed class ContentLoadFeedback : MonoBehaviour
	{
		private static ContentLoadFeedback current;

		private ContentSceneOperation operation;
		private bool dismissed;

		internal static void Watch(ContentSceneOperation operation)
		{
			if (!Application.isPlaying || operation == null)
			{
				return;
			}
			if (current != null)
			{
				Destroy(current.gameObject);
				current = null;
			}
			GameObject root = new GameObject("ContentLoadFeedback");
			DontDestroyOnLoad(root);
			ContentLoadFeedback feedback = root.AddComponent<ContentLoadFeedback>();
			feedback.operation = operation;
			current = feedback;
		}

		private void Update()
		{
			if (operation != null && operation.IsDone && !operation.Failed)
			{
				Destroy(gameObject);
			}
		}

		private void OnDestroy()
		{
			if (current == this)
			{
				current = null;
			}
		}

		private void OnGUI()
		{
			if (operation == null)
			{
				return;
			}
			bool failed = operation.Failed;
			if (!failed && !operation.IsDownloading)
			{
				return;
			}
			GUI.depth = -32000;
			float width = Mathf.Min(Screen.width * 0.6f, 520f);
			Rect box = new Rect((Screen.width - width) / 2f, Screen.height * 0.4f, width, failed ? 120f : 70f);
			GUI.color = new Color(0f, 0f, 0f, 0.8f);
			GUI.DrawTexture(box, Texture2D.whiteTexture);
			GUI.color = Color.white;
			GUIStyle label = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.Max(16, Screen.height / 36), wordWrap = true };
			Rect text = new Rect(box.x + 10f, box.y + 6f, box.width - 20f, 50f);
			GUI.Label(text, ContentSceneLoader.FeedbackText(operation.Progress, failed), label);
			if (!failed)
			{
				Rect bar = new Rect(box.x + 20f, box.y + 50f, box.width - 40f, 10f);
				GUI.color = new Color(1f, 1f, 1f, 0.25f);
				GUI.DrawTexture(bar, Texture2D.whiteTexture);
				GUI.color = new Color(0.3f, 0.75f, 1f, 1f);
				GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01(operation.Progress), bar.height), Texture2D.whiteTexture);
				GUI.color = Color.white;
			}
			else if (!dismissed && GUI.Button(new Rect(box.x + box.width / 2f - 60f, box.y + 66f, 120f, 36f), "OK"))
			{
				dismissed = true;
				Destroy(gameObject);
			}
		}
	}
}
