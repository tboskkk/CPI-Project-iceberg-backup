using Disney.Kelowna.Common;
using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace ClubPenguin
{
	// The "Updating content" screen of the launch step: a full-screen overlay it builds itself (no prefab, so it works
	// before any game UI exists) with a progress bar and, when a download fails, Retry and Continue.
	public class ContentUpdateOverlay : MonoBehaviour
	{
		public const string UpdatingText = "Updating content";
		public const string FailedText = "Couldn't download content";
		public const string RetryText = "Retry";
		public const string ContinueText = "Continue";

		public Action OnRetry;
		public Action OnContinue;

		private Text title;
		private RectTransform fill;
		private GameObject buttons;
		private GameObject ownedEventSystem;

		public static ContentUpdateOverlay Create()
		{
			GameObject root = new GameObject("ContentUpdateOverlay");
			DontDestroyOnLoad(root);
			Canvas canvas = root.AddComponent<Canvas>();
			canvas.renderMode = RenderMode.ScreenSpaceOverlay;
			canvas.sortingOrder = short.MaxValue;
			CanvasScaler scaler = root.AddComponent<CanvasScaler>();
			scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
			scaler.referenceResolution = new Vector2(1280f, 720f);
			scaler.matchWidthOrHeight = 0.5f;
			root.AddComponent<GraphicRaycaster>();
			ContentUpdateOverlay overlay = root.AddComponent<ContentUpdateOverlay>();
			overlay.Build(root.transform);
			overlay.ownedEventSystem = EnsureEventSystem();
			return overlay;
		}

		// Retry/Continue must be clickable no matter what the boot scene has enabled at this moment: make sure a live EventSystem
		// with the Input System module exists. Returns the one it made (to destroy on Close) or null if one was already live.
		public static GameObject EnsureEventSystem()
		{
			EventSystem existing = FindFirstObjectByType<EventSystem>();
			if (existing != null && existing.isActiveAndEnabled)
			{
				Debug.Log("[ContentUpdateOverlay] live EventSystem found: " + existing.name + ", module " + (existing.currentInputModule != null ? existing.currentInputModule.GetType().Name : "none yet"));
				return null;
			}
			GameObject go = new GameObject("ContentUpdateEventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
			if (Application.isPlaying)
			{
				DontDestroyOnLoad(go);
			}
			Debug.Log("[ContentUpdateOverlay] no live EventSystem (" + (existing == null ? "none in scene" : existing.name + " disabled") + "): created one");
			return go;
		}

		internal static Font DefaultFont()
		{
			Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
			return font != null ? font : Font.CreateDynamicFontFromOSFont("Arial", 24);
		}

		internal static RectTransform NewRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
		{
			GameObject go = new GameObject(name, typeof(RectTransform));
			RectTransform rect = (RectTransform)go.transform;
			rect.SetParent(parent, false);
			rect.anchorMin = anchorMin;
			rect.anchorMax = anchorMax;
			rect.offsetMin = offsetMin;
			rect.offsetMax = offsetMax;
			return rect;
		}

		internal static Text NewText(string name, Transform parent, string text, int size, Vector2 anchorMin, Vector2 anchorMax)
		{
			RectTransform rect = NewRect(name, parent, anchorMin, anchorMax, Vector2.zero, Vector2.zero);
			Text label = rect.gameObject.AddComponent<Text>();
			label.font = DefaultFont();
			label.fontSize = size;
			label.alignment = TextAnchor.MiddleCenter;
			label.color = Color.white;
			label.text = text;
			return label;
		}

		private void Build(Transform root)
		{
			RectTransform background = NewRect("Background", root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
			background.gameObject.AddComponent<Image>().color = new Color(0.04f, 0.1f, 0.2f, 0.96f);
			title = NewText("Title", background, UpdatingText, 40, new Vector2(0.1f, 0.55f), new Vector2(0.9f, 0.7f));

			RectTransform bar = NewRect("Bar", background, new Vector2(0.2f, 0.47f), new Vector2(0.8f, 0.5f), Vector2.zero, Vector2.zero);
			bar.gameObject.AddComponent<Image>().color = new Color(1f, 1f, 1f, 0.2f);
			fill = NewRect("Fill", bar, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero);
			fill.gameObject.AddComponent<Image>().color = new Color(0.3f, 0.75f, 1f, 1f);

			buttons = NewRect("Buttons", background, new Vector2(0.3f, 0.3f), new Vector2(0.7f, 0.42f), Vector2.zero, Vector2.zero).gameObject;
			NewButton(buttons.transform, RetryText, new Vector2(0f, 0f), new Vector2(0.45f, 1f), () => { if (OnRetry != null) OnRetry(); });
			NewButton(buttons.transform, ContinueText, new Vector2(0.55f, 0f), new Vector2(1f, 1f), () => { if (OnContinue != null) OnContinue(); });
			buttons.SetActive(false);
		}

		internal static Text NewButton(Transform parent, string text, Vector2 anchorMin, Vector2 anchorMax, Action onClick)
		{
			RectTransform rect = NewRect(text + "Button", parent, anchorMin, anchorMax, Vector2.zero, Vector2.zero);
			Image image = rect.gameObject.AddComponent<Image>();
			image.color = new Color(0.2f, 0.55f, 0.9f, 1f);
			Button button = rect.gameObject.AddComponent<Button>();
			button.targetGraphic = image;
			button.onClick.AddListener(() => onClick());
			return NewText("Text", rect, text, 30, Vector2.zero, Vector2.one);
		}

		// Called every frame by the launch step.
		public void Refresh(ContentUpdateFlow flow)
		{
			bool choosing = flow.Current == ContentUpdateFlow.State.AwaitingChoice;
			title.text = choosing ? FailedText : UpdatingText;
			buttons.SetActive(choosing);
			float progress = flow.Download != null ? Mathf.Clamp01(flow.Download.Progress) : 0f;
			fill.anchorMax = new Vector2(choosing ? fill.anchorMax.x : progress, 1f);
		}

		public void Close()
		{
			if (ownedEventSystem != null)
			{
				Destroy(ownedEventSystem);
			}
			Destroy(gameObject);
		}
	}
}
