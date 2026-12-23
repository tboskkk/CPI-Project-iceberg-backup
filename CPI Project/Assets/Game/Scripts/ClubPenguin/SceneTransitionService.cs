using ClubPenguin.Analytics;
using ClubPenguin.Core;
using ClubPenguin.UI;
using DevonLocalization.Core;
using Disney.Kelowna.Common;
using Disney.Kelowna.Common.DataModel;
using Disney.LaunchPadFramework;
using Disney.MobileNetwork;
using Disney.Native;
using System.Collections;
using System.Collections.Generic;
using Tweaker.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Scripting.LifecycleManagement;

namespace ClubPenguin
{
	[NoAutoStaticsCleanup]
	public class SceneTransitionService : MonoBehaviour
	{
		public enum SceneArgs
		{
			ReturnTargetScene,
			ShowCellPhoneOnEnterScene,
			LoadingScreenOverride,
			ShowCatalogOnEntry,
			ShowAvailableMarketingLoadingScreen
		}

		private struct SceneAudio
		{
			public string SceneName;

			public string AudioPrefabContentKey;

			public GameObject AudioPrefab;
		}

		private struct AsyncSceneLoadRequest
		{
			public string Name;

			public ContentSceneOperation Operation;

			public AsyncSceneLoadRequest(string name, ContentSceneOperation operation)
			{
				Name = name;
				Operation = operation;
			}
		}

		private struct SceneLoadingRequest
		{
			public readonly string SceneName;

			public readonly AssetRequest<Object> Request;

			public SceneLoadingRequest(string sceneName, AssetRequest<Object> request)
			{
				SceneName = sceneName;
				Request = request;
			}
		}

		public const string DEFAULT_TRANSITION_SCENE = "Loading";

		private readonly Dictionary<string, SceneDefinition> sceneDefinitions = new Dictionary<string, SceneDefinition>();

		private EventDispatcher dispatcher;

		private Dictionary<string, object> currentSceneArgs = new Dictionary<string, object>();

		private SceneSplashScreenController splashScreenController;

		private SceneAudio sceneAudio;

		private string audioTargetScene;

		private bool fallbackWanted;

		private GameObject fallbackAudio;

		private string fallbackEvent;

		private readonly MissedRoomAudio missedAudio = new MissedRoomAudio();

		private List<string> sceneAssetKeys;

		public LoadSceneMode LoadingMode = LoadSceneMode.Single;

		private bool isCancelRequested = false;

		private string cancellationScene;

		private ApplicationService appService;

		private string currentScene;

		private LinkedList<AsyncSceneLoadRequest> asyncLoadingScenes = new LinkedList<AsyncSceneLoadRequest>();

		private bool overrideSceneActivation = false;

		[Tweakable("SceneLoader.SceneTransitions.EnableAsyncSceneLoad", Description = "Disable loading scenes asynchronously. This will cause the loading screen to freeze while loading a scene.")]
		private static bool enableAsyncSceneLoad = true;

		[Tweakable("SceneLoader.SceneTransitions.EnableAsyncTranstionLoad", Description = "Disable loading the transition scene asynchronously.")]
		private static bool enableAsyncTranstionLoad = true;

		[Tweakable("SceneLoader.SceneTransitions.transitionSceneDelay", Description = "Number of frames to wait in transition scene before loading target scene.")]
		private static int transitionSceneDelay = 0;

		private bool isHardCancelRequested;

		// On the way back from a room that was not reached.
		private bool isReturning;

		private bool isLoadingScene;

		private bool contentLoadFailed;

		private float contentProgress;

		private bool isDownloadingContent;

		private const string DownloadStoppedError = "the download stopped";

		private readonly object roomDownloadLoading = new object();

		private string downloadingRoom;

		private string downloadedRoom;

		private int roomDownloadCount;

		// Decorations that couldn't be downloaded before the trip started: the trip doesn't wait for them again.
		private readonly HashSet<string> downloadedRoomMissing = new HashSet<string>();

		private readonly HashSet<string> skippedDecorations = new HashSet<string>();

		public bool IsTransitioning
		{
			get;
			private set;
		}

		// 0..1 while the scene being loaded is downloading content from the CDN; read by the loading screen.
		public float ContentProgress
		{
			get
			{
				return contentProgress;
			}
		}

		public bool IsDownloadingContent
		{
			get
			{
				return isDownloadingContent;
			}
		}

		// Until a trip has ended completely, also after IsTransitioning turned false.
		public bool IsLoadingScene
		{
			get
			{
				return isLoadingScene;
			}
		}

		public string CurrentScene
		{
			get
			{
				return currentScene;
			}
		}

		public bool AllowSceneActivation()
		{
			overrideSceneActivation = true;
			for (LinkedListNode<AsyncSceneLoadRequest> linkedListNode = asyncLoadingScenes.First; linkedListNode != null; linkedListNode = linkedListNode.Next)
			{
				linkedListNode.Value.Operation.AllowSceneActivation = true;
			}
			return asyncLoadingScenes.Count > 0;
		}

		public void Awake()
		{
			dispatcher = Service.Get<EventDispatcher>();
			appService = Service.Get<ApplicationService>();
			splashScreenController = Service.Get<Canvas>().GetComponentInChildren<SceneSplashScreenController>();
		}

		public void SetScenesFromManifest(Manifest manifest)
		{
			sceneDefinitions.Clear();
			ScriptableObject[] assets = manifest.Assets;
			for (int i = 0; i < assets.Length; i++)
			{
				SceneDefinition sceneDefinition = (SceneDefinition)assets[i];
				sceneDefinitions.Add(sceneDefinition.SceneName, sceneDefinition);
			}
		}

		public object GetSceneArg(string key)
		{
			object value = null;
			currentSceneArgs.TryGetValue(key, out value);
			return value;
		}

		public bool HasSceneArg(string key)
		{
			return currentSceneArgs.ContainsKey(key);
		}

		public void CancelTransition(string scene)
		{
			if (scene == null)
			{
				scene = ((currentScene != null) ? currentScene : Service.Get<GameSceneConfig>().HomeSceneName);
			}
			if (asyncLoadingScenes.Count > 0)
			{
				AllowSceneActivation();
			}
			isCancelRequested = true;
			cancellationScene = scene;
		}

		public void HardCancelTransition()
		{
			AllowSceneActivation();
			isHardCancelRequested = true;
		}

		public void LoadScene(string scene, string transitionScene, Dictionary<string, object> sceneArgs = null, bool allowActivation = true)
		{
			if (IsTransitioning)
			{
				Log.LogError(this, "LoadScene called when a scene transition is currently taking place.");
			}
			else if (!appService.IsAppResuming)
			{
				if (string.IsNullOrEmpty(transitionScene))
				{
					transitionScene = "Loading";
				}
				cancelRoomDownload();
				skippedDecorations.Clear();
				if (scene == downloadedRoom)
				{
					skippedDecorations.UnionWith(downloadedRoomMissing);
				}
				// A paused minigame stops time; leaving it must not leave the next scene frozen.
				Time.timeScale = 1f;
				IsTransitioning = true;
				dispatcher.DispatchEvent(new SceneTransitionEvents.SetIsTransitioningFlag(true));
				CoroutineRunner.StartPersistent(loadScene(scene, transitionScene, sceneArgs, allowActivation), this, "loadScene-" + scene);
			}
		}

		// For a player standing in a room who wants to go to one that isn't in the main download. True: it is being downloaded
		// behind the normal loading screen, and travel is called when it's here. If that fails the player gets a message and is
		// still in the room they were in, on the server too. False: nothing to wait for, travel now.
		public bool DownloadRoomFirst(string scene, Dictionary<string, object> sceneArgs, string currentRoom, System.Action travel)
		{
			if (scene == downloadedRoom || IsTransitioning)
			{
				return false;
			}
			if (scene == downloadingRoom)
			{
				return true;
			}
			if (string.IsNullOrEmpty(currentRoom) || currentRoom != currentScene || scene == currentScene || ContentSceneLoader.IsInBuild(scene))
			{
				return false;
			}
			cancelRoomDownload();
			downloadingRoom = scene;
			CoroutineRunner.StartPersistent(downloadRoom(scene, sceneArgs, currentRoom, travel, roomDownloadCount), this, "downloadRoom-" + scene);
			return true;
		}

		private IEnumerator downloadRoom(string scene, Dictionary<string, object> sceneArgs, string currentRoom, System.Action travel, int download)
		{
			LoadingController loadingController = Service.Get<LoadingController>();
			loadingController.AddLoadingSystem(roomDownloadLoading);
			yield return splashScreenController.LoadSplashScreen(scene, sceneArgs);
			List<string> parts = new List<string> { scene };
			SceneDefinition sceneDefinition;
			if (sceneDefinitions.TryGetValue(scene, out sceneDefinition) && sceneDefinition != null)
			{
				parts.AddRange(getCurrentAdditiveScenes(sceneDefinition));
			}
			string error = null;
			downloadedRoomMissing.Clear();
			for (int i = 0; i < parts.Count && error == null; i++)
			{
				if (download != roomDownloadCount)
				{
					yield break;
				}
				ContentSceneOperation operation = ContentSceneLoader.PrepareAsync(parts[i]);
				DownloadStall stall = new DownloadStall();
				while (!operation.IsDone && error == null)
				{
					setContentProgress(operation.IsDownloading ? (float?)operation.Progress : null);
					yield return null;
					if (download != roomDownloadCount)
					{
						yield break;
					}
					if (!loadingController.HasLoadingSystem(roomDownloadLoading))
					{
						// The loading screen gave up first, with its own message.
						cancelRoomDownload();
						yield break;
					}
					if (stall.Tick(operation))
					{
						error = DownloadStoppedError;
					}
					if (stall.Moved)
					{
						loadingController.RestartTimeout();
					}
				}
				if (operation.IsDone && operation.Failed)
				{
					error = operation.Error ?? "unknown error";
				}
				if (error != null && !roomNeeds(scene, parts[i]))
				{
					logMissingDecoration(scene, parts[i], error);
					downloadedRoomMissing.Add(parts[i]);
					error = null;
				}
			}
			if (download != roomDownloadCount)
			{
				yield break;
			}
			if (error == null)
			{
				setContentProgress(null);
				downloadingRoom = null;
				downloadedRoom = scene;
				try
				{
					// Adds its own loading systems, so the loading screen stays up.
					travel();
				}
				finally
				{
					downloadedRoom = null;
					removeRoomDownloadLoading();
				}
				yield break;
			}
			cancelRoomDownload();
			Debug.LogError("Could not download room " + scene + ": " + error);
			ContentNoticePopup.Show(ContentNoticePopup.DownloadFailedText, delegate
			{
				if (currentScene == currentRoom && !IsTransitioning)
				{
					travel();
				}
			}, delegate
			{
				if (currentScene == currentRoom && !IsTransitioning)
				{
					forgetMissedSpawn();
				}
			});
		}

		public void ForgetMissedRoom()
		{
			forgetMissedSpawn();
			forgetMissedRoomPosition();
		}

		// Where to appear in the room that was not reached: it must not be used in the next one.
		private static void forgetMissedSpawn()
		{
			CPDataEntityCollection dataEntityCollection = Service.Get<CPDataEntityCollection>();
			if (!dataEntityCollection.LocalPlayerHandle.IsNull && dataEntityCollection.HasComponent<SpawnData>(dataEntityCollection.LocalPlayerHandle))
			{
				dataEntityCollection.RemoveComponent<SpawnData>(dataEntityCollection.LocalPlayerHandle);
			}
		}

		// The player may already have appeared in the room, which is only left when its scene is gone. Travel to a room
		// starts by clearing the last position, also the one kept for a pause; the way back doesn't, and would use it in the
		// previous room.
		private static void forgetMissedRoomPosition()
		{
			CPDataEntityCollection dataEntityCollection = Service.Get<CPDataEntityCollection>();
			PositionData position;
			if (!dataEntityCollection.LocalPlayerHandle.IsNull && dataEntityCollection.TryGetComponent(dataEntityCollection.LocalPlayerHandle, out position))
			{
				position.Position = Vector3.zero;
			}
			if (!dataEntityCollection.LocalPlayerHandle.IsNull && dataEntityCollection.HasComponent<PausedStateData>(dataEntityCollection.LocalPlayerHandle))
			{
				dataEntityCollection.RemoveComponent<PausedStateData>(dataEntityCollection.LocalPlayerHandle);
			}
		}

		// Also what a newer trip does to one that is still downloading. The files keep coming in; only the trip is dropped.
		private void cancelRoomDownload()
		{
			roomDownloadCount++;
			if (downloadingRoom != null)
			{
				downloadingRoom = null;
				setContentProgress(null);
				removeRoomDownloadLoading();
			}
		}

		private void removeRoomDownloadLoading()
		{
			LoadingController loadingController = Service.Get<LoadingController>();
			if (loadingController.HasLoadingSystem(roomDownloadLoading))
			{
				loadingController.RemoveLoadingSystem(roomDownloadLoading);
			}
		}

		public IEnumerator SwapScene(string scene, Dictionary<string, object> sceneArgs = null)
		{
			HashSet<string> currentSceneParts = new HashSet<string>
			{
				currentScene
			};
			SceneDefinition sceneDefinition;
			if (sceneDefinitions.TryGetValue(currentScene, out sceneDefinition))
			{
				currentSceneParts.UnionWith(getCurrentAdditiveScenes(sceneDefinition));
			}
			HashSet<string> targetSceneParts = new HashSet<string>
			{
				scene
			};
			if (sceneDefinitions.TryGetValue(scene, out sceneDefinition))
			{
				targetSceneParts.UnionWith(getCurrentAdditiveScenes(sceneDefinition));
			}
			SceneSwapPlan plan = SceneSwapPlan.Compute(currentSceneParts, targetSceneParts);
			if (!plan.HasCommon)
			{
				Log.LogErrorFormatted(this, "No common scene parts between {0} and {1}, scene swapping not supported", currentScene, scene);
				yield return loadScene(scene, "Loading", sceneArgs, true);
				yield break;
			}
			targetSceneParts = new HashSet<string>(plan.ToLoad);
			SceneSwapPlan.Outcome outcome = new SceneSwapPlan.Outcome();
			yield return SceneSwapPlan.PrepareThenUnload(plan, ContentSceneLoader.PrepareAsync, unloadSwapPart, onSceneContentFailed, outcome);
			if (outcome.Failed)
			{
				yield break;
			}
			if (plan.ToUnload.Count > 0)
			{
				yield return Resources.UnloadUnusedAssets();
			}
			if (targetSceneParts.Count > 0)
			{
				IsTransitioning = true;
				targetSceneParts.Remove(scene);
				yield return loadTargetScene(scene, targetSceneParts, LoadSceneMode.Additive, true);
				IsTransitioning = false;
			}
			if (sceneAudio.AudioPrefab == null)
			{
				yield return loadSceneAudioPrefab(scene);
			}
			SceneManager.SetActiveScene(SceneManager.GetSceneByName(scene));
			currentScene = scene;
		}

		private IEnumerator unloadSwapPart(string unloadScene)
		{
			yield return ContentSceneLoader.UnloadAsync(unloadScene);
			if (sceneAudio.SceneName == unloadScene)
			{
				unpinCurrentAudioPrefab();
			}
		}

		private IEnumerator loadScene(string scene, string transitionScene, Dictionary<string, object> sceneArgs, bool allowActivation)
		{
			isLoadingScene = true;
			contentLoadFailed = false;
			stopCurrentRoomTimer();
			startJoinRoomBI(scene);
			yield return splashScreenController.LoadSplashScreen(scene, sceneArgs);
			prepareForSceneTransition(scene, transitionScene, sceneArgs);
			yield return loadTransitionScene(transitionScene);
			yield return cleanupPreviousScene();
			scene = checkTransitionCancelled(scene);
			if (isReturning)
			{
				isReturning = false;
				forgetMissedSpawn();
				// From the start screen the player may log in to the missed room again, where these are right.
				if (scene != Service.Get<GameSceneConfig>().HomeSceneName)
				{
					forgetMissedRoomPosition();
				}
			}
			yield return loadSceneAudioPrefab(scene);
			if (!isCancelRequested)
			{
				yield return loadTargetScene(scene, allowActivation);
			}
			isLoadingScene = false;
			if (isCancelRequested)
			{
				IsTransitioning = false;
				dispatcher.DispatchEvent(new SceneTransitionEvents.SetIsTransitioningFlag(false));
				stopJoinRoomBI(scene, "failure");
				isReturning = true;
				LoadScene(cancellationScene, "Loading");
				isReturning &= IsTransitioning;
			}
			else if (isHardCancelRequested)
			{
				IsTransitioning = false;
				dispatcher.DispatchEvent(new SceneTransitionEvents.SetIsTransitioningFlag(false));
				stopJoinRoomBI(scene, "failure");
			}
			else if (contentLoadFailed)
			{
				// ZoneTransitionService takes the player back.
				stopJoinRoomBI(scene, "failure");
			}
			else
			{
				Crittercism.SetValue("previousScene", currentScene);
				Crittercism.SetValue("currentScene", scene);
				Crittercism.LeaveBreadcrumb(string.Format("Transitioned scene from '{0}' to '{1}'", currentScene, scene));
				currentScene = scene;
				startLoggingTargetScene();
				stopJoinRoomBI(scene, "success");
			}
		}

		private void stopCurrentRoomTimer()
		{
			Service.Get<ICPSwrveService>().EndTimer("room");
		}

		private void startJoinRoomBI(string scene)
		{
			if (scene != "Home" && scene != "Boot")
			{
				Service.Get<ICPSwrveService>().StartTimer("join_room", "join_room", null, scene);
			}
		}

		private void stopJoinRoomBI(string scene, string result)
		{
			if (scene != "Home" && scene != "Boot")
			{
				Service.Get<ICPSwrveService>().EndTimer("join_room", null, result);
			}
		}

		private void prepareForSceneTransition(string scene, string transitionScene, Dictionary<string, object> sceneArgs)
		{
			dispatcher.DispatchEvent(new SceneTransitionEvents.TransitionStart(scene));
			if (MonoSingleton<NativeAccessibilityManager>.Instance.AccessibilityLevel == NativeAccessibilityLevel.VOICE)
			{
				string tokenTranslation = Service.Get<Localizer>().GetTokenTranslation("GlobalUI.Accessibility.Loading");
				MonoSingleton<NativeAccessibilityManager>.Instance.Native.Speak(tokenTranslation);
			}
			LoadingController loadingController = Service.Get<LoadingController>();
			loadingController.AddLoadingSystem(this);
			if (string.IsNullOrEmpty(transitionScene))
			{
				transitionScene = "Loading";
			}
			CoroutineRunner.StopTransientCoroutines();
			if (sceneArgs != null)
			{
				currentSceneArgs = sceneArgs;
			}
			else
			{
				currentSceneArgs.Clear();
			}
		}

		private IEnumerator loadTransitionScene(string transitionScene)
		{
			if (SceneManager.GetActiveScene().name.Equals(transitionScene))
			{
				yield break;
			}
			if (enableAsyncTranstionLoad)
			{
				yield return ContentSceneLoader.LoadAsync(transitionScene, LoadingMode);
			}
			else
			{
				ContentSceneLoader.Load(transitionScene, LoadingMode);
			}
			if (transitionSceneDelay > 0)
			{
				int counter = transitionSceneDelay;
				while (counter > 0)
				{
					counter--;
					yield return null;
				}
			}
		}

		private IEnumerator cleanupPreviousScene()
		{
			audioTargetScene = null;
			missedAudio.Cancel();
			stopFallbackAudio();
			unpinCurrentAudioPrefab();
			SceneRefs.ClearAll();
			ClubPenguin.Core.SceneRefs.ClearAll();
			if (sceneAssetKeys != null)
			{
				for (int i = 0; i < sceneAssetKeys.Count; i++)
				{
					Content.TryUnpinBundle(sceneAssetKeys[i]);
				}
			}
			Content.BundleManager.UnmountUnusedBundles();
			yield return null;
		}

		private string checkTransitionCancelled(string scene)
		{
			if (isCancelRequested)
			{
				isCancelRequested = false;
				isReturning = true;
				AllowSceneActivation();
				if (cancellationScene != null)
				{
					scene = cancellationScene;
					cancellationScene = null;
				}
			}
			return scene;
		}

		private IEnumerator loadSceneAudioPrefab(string scene)
		{
			audioTargetScene = scene;
			SceneDefinition sceneDefinition;
			bool hasDefinition = sceneDefinitions.TryGetValue(scene, out sceneDefinition);
			PrefabContentKey audioContentKey = hasDefinition ? sceneDefinition.SceneAudioContentKey : null;
			bool keyInManifest = audioContentKey != null && !string.IsNullOrEmpty(audioContentKey.Key) && Content.ContainsKey(audioContentKey);
			if (SceneAudioPolicy.Decide(hasDefinition, keyInManifest) == SceneAudioStep.Skip)
			{
				Debug.LogWarning("[MUSICDIAG] scene '" + scene + "': " + (!hasDefinition ? "no scene definition" : "audio key '" + (audioContentKey == null ? "<null>" : audioContentKey.Key) + "' is empty or NOT in the content manifest") + ", no scene audio loaded");
				yield break;
			}
			Debug.Log("[MUSICDIAG] scene '" + scene + "': loading audio key '" + audioContentKey.Key + "'");
			missedAudio.Begin();
			AssetRequest<GameObject> audioRequest = Content.LoadAsync(audioContentKey);
			float waited = 0f;
			while (!audioRequest.Finished)
			{
				if (SceneAudioPolicy.ShouldStartFallback(waited, false, false, fallbackWanted))
				{
					// The room's music is still downloading: go on with the embedded track and let the real one replace it.
					startFallbackAudio(scene);
					CoroutineRunner.StartPersistent(finishSceneAudio(scene, audioContentKey, audioRequest), this, "sceneAudio-" + scene);
					yield break;
				}
				waited += Time.unscaledDeltaTime;
				yield return null;
			}
			applySceneAudio(scene, audioContentKey, audioRequest);
		}

		private IEnumerator finishSceneAudio(string scene, PrefabContentKey audioContentKey, AssetRequest<GameObject> audioRequest)
		{
			while (!audioRequest.Finished)
			{
				yield return null;
			}
			applySceneAudio(scene, audioContentKey, audioRequest);
		}

		private void applySceneAudio(string scene, PrefabContentKey audioContentKey, AssetRequest<GameObject> audioRequest)
		{
			if (!SceneAudioPolicy.ShouldKeepResult(audioTargetScene == scene))
			{
				Debug.Log("[MUSICDIAG] scene '" + scene + "': audio arrived after the player left, dropped");
				return;
			}
			if (audioRequest.Asset != null)
			{
				if (sceneAudio.AudioPrefab != null)
				{
					Log.LogErrorFormatted(this, "SceneAudio {0} for scene {1} was not properly cleaned up before loading a new one.", sceneAudio.AudioPrefab.name, sceneAudio.SceneName);
					unpinCurrentAudioPrefab();
				}
				Content.TryPinBundle(audioContentKey.Key);
				sceneAudio = default(SceneAudio);
				sceneAudio.SceneName = scene;
				sceneAudio.AudioPrefabContentKey = audioContentKey.Key;
				sceneAudio.AudioPrefab = Object.Instantiate(audioRequest.Asset);
				Object.DontDestroyOnLoad(sceneAudio.AudioPrefab);
				// The room may have loaded, and asked for its music and ambience, while they were still downloading.
				if (missedAudio.Count > 0)
				{
					Debug.Log("[MUSICDIAG] scene '" + scene + "': starting " + missedAudio.Count + " sounds that were waiting for the audio");
				}
				missedAudio.Replay(delegate(global::Fabric.Event missed)
				{
					global::Fabric.EventManager.Instance.PostEvent(missed);
				});
				stopFallbackAudio();
			}
			else
			{
				missedAudio.Cancel();
				Log.LogError(this, "Failed to load audio prefab for scene: " + scene);
				if (SceneAudioPolicy.ShouldStartFallback(0f, false, true, fallbackWanted))
				{
					startFallbackAudio(scene);
				}
			}
		}

		private void startFallbackAudio(string scene)
		{
			if (fallbackWanted)
			{
				return;
			}
			fallbackWanted = true;
			CoroutineRunner.StartPersistent(loadFallbackAudio(scene), this, "fallbackAudio-" + scene);
		}

		private IEnumerator loadFallbackAudio(string scene)
		{
			ResourceRequest request = Resources.LoadAsync<GameObject>(SceneAudioPolicy.FallbackResourceFor(scene));
			yield return request;
			// The real audio may have arrived, or the player left, in the meantime.
			if (!fallbackWanted || audioTargetScene != scene || fallbackAudio != null)
			{
				yield break;
			}
			if (request.asset == null)
			{
				Log.LogError(this, "No starter audio for scene: " + scene);
				yield break;
			}
			fallbackAudio = Object.Instantiate((GameObject)request.asset);
			Object.DontDestroyOnLoad(fallbackAudio);
			fallbackEvent = SceneAudioPolicy.FallbackEventFor(scene);
			global::Fabric.EventManager.Instance.PostEvent(fallbackEvent, global::Fabric.EventAction.PlaySound, null);
		}

		private void stopFallbackAudio()
		{
			fallbackWanted = false;
			if (fallbackAudio != null)
			{
				global::Fabric.EventManager.Instance.PostEvent(fallbackEvent, global::Fabric.EventAction.StopSound, null);
				Object.Destroy(fallbackAudio);
				fallbackAudio = null;
			}
		}

		private void unpinCurrentAudioPrefab()
		{
			if (sceneAudio.AudioPrefab != null)
			{
				Object.Destroy(sceneAudio.AudioPrefab);
				sceneAudio.AudioPrefab = null;
				Content.TryUnpinBundle(sceneAudio.AudioPrefabContentKey);
				sceneAudio.SceneName = string.Empty;
			}
		}

		private IEnumerator loadTargetScene(string sceneName, bool allowActivation)
		{
			string[] additiveScenes = null;
			SceneDefinition sceneDefinition;
			if (sceneDefinitions.TryGetValue(sceneName, out sceneDefinition))
			{
				additiveScenes = getCurrentAdditiveScenes(sceneDefinition);
			}
			if (additiveScenes == null)
			{
				additiveScenes = new string[0];
			}
			if (!(sceneDefinition == null))
			{
				yield return loadPrerequisiteContent(sceneDefinition);
			}
			yield return loadTargetScene(sceneName, additiveScenes, LoadingMode, allowActivation);
			Physics.SyncTransforms();
			IsTransitioning = false;
			dispatcher.DispatchEvent(new SceneTransitionEvents.SetIsTransitioningFlag(false));
			if (!contentLoadFailed)
			{
				dispatcher.DispatchEvent(new SceneTransitionEvents.TransitionComplete(sceneName));
			}
			Service.Get<LoadingController>().RemoveLoadingSystem(this);
		}

		private static string[] getCurrentAdditiveScenes(SceneDefinition sceneDefinition)
		{
			for (int i = 0; i < sceneDefinition.AdditiveSceneOverrides.Length; i++)
			{
				AdditiveSceneOverride additiveSceneOverride = sceneDefinition.AdditiveSceneOverrides[i];
				if (Service.Get<ContentSchedulerService>().IsDuringScheduleEventDates(additiveSceneOverride.DateDefinitionKey))
				{
					return additiveSceneOverride.AdditiveScenes;
				}
				if (!string.IsNullOrEmpty(additiveSceneOverride.PlayerPrefsKey) && DisplayNamePlayerPrefs.HasKey(additiveSceneOverride.PlayerPrefsKey))
				{
					return additiveSceneOverride.AdditiveScenes;
				}
			}
			return sceneDefinition.AdditiveScenes;
		}

		private IEnumerator loadPrerequisiteContent(SceneDefinition sceneDefinition)
		{
			yield return Service.Get<ScenePrereqContentManager>().LoadPrereqBundlesForScene(sceneDefinition.SceneName);
		}

		private IEnumerator loadTargetScene(string sceneName, IEnumerable<string> additiveScenes, LoadSceneMode mainSceneLoadingMode, bool allowActivation)
		{
			int targetFrameRate = -1;
			float fixedDeltaTime = 0f;
			SceneDefinition mainSceneDefinition;
			if (sceneDefinitions.TryGetValue(sceneName, out mainSceneDefinition))
			{
				targetFrameRate = mainSceneDefinition.TargetFrameRate;
				fixedDeltaTime = mainSceneDefinition.FixedDeltaTime;
			}
			if (targetFrameRate == -1)
			{
				targetFrameRate = 165;
			}
			if (Mathf.Approximately(0f, fixedDeltaTime))
			{
				fixedDeltaTime = 0.0333333f;
			}
			Application.targetFrameRate = targetFrameRate;
			Time.fixedDeltaTime = fixedDeltaTime;
			Queue<string> loadableScenes = new Queue<string>();
			List<SceneLoadingRequest> assetRequests = new List<SceneLoadingRequest>();
			AssetRequest<Object> mainSceneAssetRequest = null;
			sceneAssetKeys = new List<string>();
			Dictionary<string, ContentSceneOperation> downloads = new Dictionary<string, ContentSceneOperation>();
			if (isAssetBundleScene(sceneName))
			{
				mainSceneAssetRequest = Content.LoadAsync<Object>(sceneName);
			}
			else if (!ContentSceneLoader.IsInBuild(sceneName))
			{
				downloads[sceneName] = ContentSceneLoader.PrepareAsync(sceneName);
			}
			foreach (string additiveScene3 in additiveScenes)
			{
				if (skippedDecorations.Contains(additiveScene3))
				{
					continue;
				}
				if (isAssetBundleScene(additiveScene3))
				{
					assetRequests.Add(new SceneLoadingRequest(additiveScene3, Content.LoadAsync<Object>(additiveScene3)));
				}
				else
				{
					loadableScenes.Enqueue(additiveScene3);
					if (RoomLoadOrder.ExtraScenesWait(mainSceneLoadingMode))
					{
						// Only downloads it, while the room loads.
						downloads[additiveScene3] = ContentSceneLoader.PrepareAsync(additiveScene3);
					}
				}
			}
			if (mainSceneAssetRequest != null)
			{
				while (!mainSceneAssetRequest.Finished)
				{
					setContentProgress(mainSceneAssetRequest.DownloadProgress);
					yield return null;
				}
				setContentProgress(null);
			}
			SceneDownload result = new SceneDownload();
			yield return waitForDownload(sceneName, downloads, result);
			if (result.Error != null)
			{
				onSceneContentFailed(sceneName, result.Error);
				overrideSceneActivation = false;
				yield break;
			}
			loadAvailableScene(sceneName, allowActivation, mainSceneLoadingMode);
			// The room stays in asyncLoadingScenes, so AllowSceneActivation still reaches it while we wait here.
			ContentSceneOperation roomOperation = asyncLoadingScenes.Count > 0 ? asyncLoadingScenes.Last.Value.Operation : null;
			if (roomOperation != null)
			{
				yield return RoomLoadOrder.WaitForRoom(mainSceneLoadingMode, () => roomOperation.IsDone, delegate
				{
					setContentProgress(roomOperation.IsDownloading ? (float?)roomOperation.Progress : null);
				});
				if (roomOperation.Failed)
				{
					// No room to decorate; the loop below reports the failure.
					loadableScenes.Clear();
					assetRequests.Clear();
				}
			}
			while (assetRequests.Count > 0 || loadableScenes.Count > 0)
			{
				while (loadableScenes.Count > 0)
				{
					string additiveScene = loadableScenes.Dequeue();
					yield return waitForDownload(additiveScene, downloads, result);
					if (result.Error != null)
					{
						// Never loaded, so when it arrives after all it is only in the cache for the next visit.
						if (!roomNeeds(sceneName, additiveScene))
						{
							logMissingDecoration(sceneName, additiveScene, result.Error);
						}
						else
						{
							onSceneContentFailed(additiveScene, result.Error);
						}
						continue;
					}
					SceneDefinition sceneDefinition;
					if (sceneDefinitions.TryGetValue(additiveScene, out sceneDefinition) && !(sceneDefinition == null))
					{
						yield return loadPrerequisiteContent(sceneDefinition);
					}
					loadAvailableScene(additiveScene, allowActivation, LoadSceneMode.Additive);
				}
				int i;
				for (i = 0; i < assetRequests.Count && !assetRequests[i].Request.Finished; i++)
				{
				}
				if (i < assetRequests.Count)
				{
					SceneLoadingRequest sceneLoadingRequest = assetRequests[i];
					loadableScenes.Enqueue(sceneLoadingRequest.SceneName);
					assetRequests.RemoveAt(i);
				}
				else
				{
					yield return null;
				}
			}
			while (asyncLoadingScenes.Count > 0)
			{
				AsyncSceneLoadRequest loadRequest = asyncLoadingScenes.First.Value;
				while (!loadRequest.Operation.IsDone)
				{
					setContentProgress(loadRequest.Operation.IsDownloading ? (float?)loadRequest.Operation.Progress : null);
					yield return null;
				}
				setContentProgress(null);
				if (loadRequest.Operation.Failed && !roomNeeds(sceneName, loadRequest.Name))
				{
					logMissingDecoration(sceneName, loadRequest.Name, loadRequest.Operation.Error);
				}
				else if (loadRequest.Operation.Failed)
				{
					onSceneContentFailed(loadRequest.Name, loadRequest.Operation.Error);
				}
				Crittercism.LeaveBreadcrumb(string.Format("Finished loading scene '{0}'", loadRequest.Name));
				asyncLoadingScenes.RemoveFirst();
			}
			overrideSceneActivation = false;
		}

		private sealed class SceneDownload
		{
			public string Error;
		}

		// Waits for a scene's download as long as it moves. result.Error: why it can't be loaded, or null.
		private IEnumerator waitForDownload(string sceneName, Dictionary<string, ContentSceneOperation> downloads, SceneDownload result)
		{
			result.Error = null;
			ContentSceneOperation operation;
			if (!downloads.TryGetValue(sceneName, out operation))
			{
				yield break;
			}
			DownloadStall stall = new DownloadStall();
			while (!operation.IsDone && result.Error == null)
			{
				setContentProgress(operation.IsDownloading ? (float?)operation.Progress : null);
				yield return null;
				if (stall.Tick(operation))
				{
					result.Error = DownloadStoppedError;
				}
				if (stall.Moved)
				{
					Service.Get<LoadingController>().RestartTimeout();
				}
			}
			setContentProgress(null);
			if (operation.IsDone && operation.Failed)
			{
				result.Error = operation.Error ?? "unknown error";
			}
		}

		private void setContentProgress(float? progress)
		{
			isDownloadingContent = progress.HasValue;
			contentProgress = progress.HasValue ? progress.Value : 0f;
			if (Service.IsSet<LoadingController>())
			{
				Service.Get<LoadingController>().SetContentDownloadProgress(progress);
			}
		}

		private bool roomNeeds(string room, string scene)
		{
			SceneDefinition sceneDefinition;
			bool hasDefinition = sceneDefinitions.TryGetValue(room, out sceneDefinition) && sceneDefinition != null;
			return RoomLoadOrder.RoomNeeds(room, hasDefinition ? sceneDefinition.AdditiveScenes : null, scene);
		}

		private void logMissingDecoration(string room, string scene, string error)
		{
			Log.LogErrorFormatted(this, "Room {0} opens without {1}, which could not be loaded: {2}", room, scene, error);
		}

		// A scene's content couldn't be downloaded (server down, base never uploaded): say so, and when this is a room
		// transition go back to where the player was. Never wait on it.
		private void onSceneContentFailed(string sceneName, string error)
		{
			Log.LogErrorFormatted(this, "Could not load scene {0}: {1}", sceneName, error);
			ContentNoticePopup.Show(ContentNoticePopup.DownloadFailedText);
			if (isLoadingScene)
			{
				contentLoadFailed = true;
				if (Service.IsSet<ZoneTransitionService>())
				{
					if (Service.Get<ZoneTransitionService>().GoBackToLeftRoom(currentScene))
					{
						AllowSceneActivation();
						return;
					}
					Service.Get<ZoneTransitionService>().CancelTransition();
				}
				CancelTransition(null);
			}
		}

		// A generated content manifest also lists the scenes in our packs, but a scene can't be loaded as an asset:
		// ContentSceneLoader loads those.
		private static bool isAssetBundleScene(string sceneName)
		{
			return Content.ContainsKey(sceneName) && ContentSceneLoader.AddressFor(sceneName) == null;
		}

		private void loadAvailableScene(string sceneName, bool allowActivation, LoadSceneMode loadingMode)
		{
			if (isAssetBundleScene(sceneName))
			{
				Content.TryPinBundle(sceneName);
				sceneAssetKeys.Add(sceneName);
			}
			Crittercism.LeaveBreadcrumb(string.Format("Begin load scene '{0}' loadingMode= '{1}'", sceneName, loadingMode));
			if (enableAsyncSceneLoad)
			{
				ContentSceneOperation sceneOperation = ContentSceneLoader.LoadAsync(sceneName, loadingMode, allowActivation || overrideSceneActivation);
				asyncLoadingScenes.AddLast(new AsyncSceneLoadRequest(sceneName, sceneOperation));
			}
			else
			{
				ContentSceneLoader.Load(sceneName, loadingMode);
				Crittercism.LeaveBreadcrumb(string.Format("Finished loading scene '{0}' loadingMode= '{1}'", sceneName, loadingMode));
			}
		}

		private void startLoggingTargetScene()
		{
			Service.Get<ICPSwrveService>().Action("game.room_visit", SceneManager.GetActiveScene().name);
			Service.Get<ICPSwrveService>().Funnel(Service.Get<MembershipService>().AccountFunnelName, "00", SceneManager.GetActiveScene().name);
			Service.Get<ICPSwrveService>().StartTimer("room", "room." + SceneManager.GetActiveScene().name);
		}

		private void OnDestroy()
		{
			unpinCurrentAudioPrefab();
			if (sceneAssetKeys != null)
			{
				for (int i = 0; i < sceneAssetKeys.Count; i++)
				{
					Content.TryUnpinBundle(sceneAssetKeys[i]);
				}
			}
			Content.BundleManager.UnmountUnusedBundles();
		}
	}
}
