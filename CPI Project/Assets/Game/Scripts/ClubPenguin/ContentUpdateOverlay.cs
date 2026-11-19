using Disney.Kelowna.Common;
using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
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
		private RectTransform retryRect;
		private RectTransform continueRect;
		private bool loggedChoosing;

		public enum Choice { None, Retry, Continue }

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

		// Which button a screen point (pixels, origin bottom-left) is on. Edges count.
		public static Choice ButtonAt(Vector2 screenPoint, Rect retry, Rect cont)
		{
			if (retry.Contains(screenPoint) || OnEdge(retry, screenPoint))
			{
				return Choice.Retry;
			}
			if (cont.Contains(screenPoint) || OnEdge(cont, screenPoint))
			{
				return Choice.Continue;
			}
			return Choice.None;
		}

		private static bool OnEdge(Rect r, Vector2 p)
		{
			return p.x >= r.xMin && p.x <= r.xMax && p.y >= r.yMin && p.y <= r.yMax;
		}

		private static Rect ScreenRect(RectTransform rect)
		{
			Vector3[] corners = new Vector3[4];
			rect.GetWorldCorners(corners);
			return new Rect(corners[0].x, corners[0].y, corners[2].x - corners[0].x, corners[2].y - corners[0].y);
		}

		// The boot scene's EventSystem can be live yet unusable for clicks (its module has no enabled actions), so while the
		// choice is on screen the overlay reads the mouse and the R / C keys itself. Retry/Continue are idempotent in the flow,
		// so a click the buttons also catch does no harm.
		private void Update()
		{
			if (buttons == null || !buttons.activeInHierarchy)
			{
				return;
			}
			if (!loggedChoosing)
			{
				loggedChoosing = true;
				EventSystem es = EventSystem.current;
				InputSystemUIInputModule module = es != null ? es.currentInputModule as InputSystemUIInputModule : null;
				Debug.Log("[ContentUpdateOverlay] choice shown: EventSystem " + (es != null ? es.name : "none") + ", module " + (es != null && es.currentInputModule != null ? es.currentInputModule.GetType().Name : "none") + ", point action enabled " + (module != null && module.point != null && module.point.action != null && module.point.action.enabled) + ", mouse " + (Mouse.current != null));
			}
			Choice choice = Choice.None;
			Keyboard keyboard = Keyboard.current;
			if (keyboard != null)
			{
				if (keyboard.rKey.wasPressedThisFrame)
				{
					choice = Choice.Retry;
				}
				else if (keyboard.cKey.wasPressedThisFrame)
				{
					choice = Choice.Continue;
				}
			}
			Mouse mouse = Mouse.current;
			if (choice == Choice.None && mouse != null && mouse.leftButton.wasPressedThisFrame && retryRect != null && continueRect != null)
			{
				choice = ButtonAt(mouse.position.ReadValue(), ScreenRect(retryRect), ScreenRect(continueRect));
			}
			if (choice == Choice.Retry && OnRetry != null)
			{
				OnRetry();
			}
			else if (choice == Choice.Continue && OnContinue != null)
			{
				OnContinue();
			}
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
			retryRect = NewButton(buttons.transform, RetryText, new Vector2(0f, 0f), new Vector2(0.45f, 1f), () => { if (OnRetry != null) OnRetry(); }).transform.parent as RectTransform;
			continueRect = NewButton(buttons.transform, ContinueText, new Vector2(0.55f, 0f), new Vector2(1f, 1f), () => { if (OnContinue != null) OnContinue(); }).transform.parent as RectTransform;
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
