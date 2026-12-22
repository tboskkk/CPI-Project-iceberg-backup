using ClubPenguin.Core;
using Disney.Kelowna.Common;
using Disney.LaunchPadFramework;
using Disney.MobileNetwork;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ClubPenguin
{
	public class HomeScreenTakeoverController : MonoBehaviour
	{
		public PrefabContentKey DefaultHomeScreen;

		public Transform TargetParent;

		private void Awake()
		{
			Service.Get<LoadingController>().AddLoadingSystem(this);
			CoroutineRunner.Start(Service.Get<GameData>().LoadDataForDefinitions(InitGameDataAction.DefinitionTypesToLoadAfterBoot, OnDefinitionsLoaded), this, "Service.Get<GameData>().LoadDataForDefinitions(InitGameDataAction.DefinitionTypesToLoadAfterBoot, OnDefinitionsLoaded)");
		}

		// The server's dated party windows decide which home screen runs. They are fetched once at launch; wait for that for a
		// moment, or the screen would follow last session's cached schedule for one more launch.
		private const float FIRST_FETCH_WAIT_SECONDS = 2.5f;

		private void OnDefinitionsLoaded()
		{
			CoroutineRunner.Start(waitForScheduleThenPick(), this, "waitForScheduleThenPick");
		}

		private IEnumerator waitForScheduleThenPick()
		{
			float waited = 0f;
			while (AnnualEventsController3000.Instance != null && AnnualEventsController3000.Instance.WaitingForFirstFetch && waited < FIRST_FETCH_WAIT_SECONDS)
			{
				waited += Time.unscaledDeltaTime;
				yield return null;
			}
			pickHomeScreen();
		}

		private void pickHomeScreen()
		{
			PrefabContentKey key = DefaultHomeScreen;
			Dictionary<string, HomeScreenTakeoverDefinition> dictionary = Service.Get<GameData>().Get<Dictionary<string, HomeScreenTakeoverDefinition>>();
			foreach (KeyValuePair<string, HomeScreenTakeoverDefinition> item in dictionary)
			{
				ScheduledEventDateDefinition scheduledEventDatedDef = Service.Get<IGameData>().Get<Dictionary<int, ScheduledEventDateDefinition>>()[item.Value.DateDefinitionKey.Id];
				if (Service.Get<ContentSchedulerService>().IsDuringScheduleEventDates(scheduledEventDatedDef))
				{
					if (Content.ContainsKey(item.Value.TakeOverPrefabContentKey))
					{
						key = item.Value.TakeOverPrefabContentKey;
						break;
					}
					Log.LogErrorFormatted(this, "The home screen prefab {0} for the scheduled event {1} is was not found, falling back to another", item.Value.TakeOverPrefabContentKey, item.Value.name);
				}
			}
			// Persistent: a coroutine stopped by a scene change would never take the loading screen away.
			CoroutineRunner.StartPersistent(showHomeScreen(key), this, "showHomeScreen");
		}

		// Each party's home screen is its own download, so it can fail alone. The default one comes with the title screen
		// itself and is shown instead; the loading screen goes away in every case.
		private IEnumerator showHomeScreen(PrefabContentKey key)
		{
			AssetRequest<GameObject> request = startLoad(key);
			while (request != null && !request.Finished && !request.Cancelled)
			{
				yield return null;
			}
			GameObject prefab = loadedPrefab(request);
			if (prefab == null && key != DefaultHomeScreen)
			{
				Debug.LogWarning("The home screen " + key.Key + " could not be loaded, showing the default one");
				request = startLoad(DefaultHomeScreen);
				while (request != null && !request.Finished && !request.Cancelled)
				{
					yield return null;
				}
				prefab = loadedPrefab(request);
			}
			try
			{
				if (prefab == null)
				{
					Debug.LogError("The default home screen could not be loaded");
				}
				else if (TargetParent != null)
				{
					Instantiate(prefab, TargetParent);
				}
			}
			finally
			{
				Service.Get<LoadingController>().RemoveLoadingSystem(this);
			}
		}

		private AssetRequest<GameObject> startLoad(PrefabContentKey key)
		{
			try
			{
				return Content.LoadAsync(key);
			}
			catch (Exception e)
			{
				Debug.LogException(e);
				return null;
			}
		}

		private static GameObject loadedPrefab(AssetRequest<GameObject> request)
		{
			return request == null || request.Cancelled ? null : request.Asset;
		}
	}
}
