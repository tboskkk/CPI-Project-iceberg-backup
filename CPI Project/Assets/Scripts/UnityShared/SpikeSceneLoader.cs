// SPIKE (throwaway): load a scene from Addressables when it isn't in Build Settings.
using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceProviders;
using UnityEngine.SceneManagement;

public static class SpikeSceneLoader
{
	private class Host : MonoBehaviour
	{
		private IEnumerator Start()
		{
			string scene = System.Environment.GetEnvironmentVariable("CPI_SPIKE_LOADSCENE");
			yield return new WaitForSecondsRealtime(45f);
			Debug.Log("SPIKE: auto-loading " + scene + " (in build: " + InBuild(scene) + ")");
			float t = Time.realtimeSinceStartup;
			yield return LoadEither(scene, LoadSceneMode.Additive);
			Scene loaded = SceneManager.GetSceneByName(scene);
			Debug.Log("SPIKE: auto-load done in " + (Time.realtimeSinceStartup - t) + "s; loaded=" + loaded.isLoaded + " roots=" + (loaded.isLoaded ? loaded.rootCount : -1));
		}
	}

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
	private static void Boot()
	{
		if (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("CPI_SPIKE_LOADSCENE")))
		{
			GameObject go = new GameObject("SpikeSceneLoaderHost");
			UnityEngine.Object.DontDestroyOnLoad(go);
			go.AddComponent<Host>();
		}
	}

	public static bool InBuild(string name)
	{
		return Application.CanStreamedLevelBeLoaded(name);
	}

	public static string AddressFor(string name)
	{
		foreach (var locator in Addressables.ResourceLocators)
		{
			foreach (object key in locator.Keys)
			{
				string s = key as string;
				if (s != null && s.EndsWith(".unity", StringComparison.OrdinalIgnoreCase) && string.Equals(Path.GetFileNameWithoutExtension(s), name, StringComparison.OrdinalIgnoreCase))
				{
					return s;
				}
			}
		}
		return null;
	}

	public static AsyncOperationHandle<SceneInstance> Load(string name, LoadSceneMode mode)
	{
		if (Addressables.InternalIdTransformFunc == null)
		{
			Disney.Kelowna.Common.RemoteCatalogRedirect.Install();
		}
		string address = AddressFor(name);
		Debug.Log("SPIKE: scene " + name + " not in build; Addressables address " + (address ?? "<none>"));
		var handle = Addressables.LoadSceneAsync(address ?? name, mode, true);
		handle.Completed += h => Debug.Log("SPIKE: scene " + name + " load " + h.Status + (h.OperationException != null ? " " + h.OperationException : ""));
		return handle;
	}

	public static IEnumerator LoadBoxed(string name, LoadSceneMode mode)
	{
		return Load(name, mode);
	}

	public static IEnumerator LoadEither(string name, LoadSceneMode mode)
	{
		if (InBuild(name))
		{
			yield return SceneManager.LoadSceneAsync(name, mode);
		}
		else
		{
			yield return Load(name, mode);
		}
	}
}
