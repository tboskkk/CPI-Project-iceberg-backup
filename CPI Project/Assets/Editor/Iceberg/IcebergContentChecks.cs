using System;
using Disney.Kelowna.Common;
using UnityEditor;
using UnityEngine;

// Headless checks for the Iceberg content model and runtime (Plan B):
//   tools/iceberg-checks.sh IcebergContentChecks
// Passes only when the log says "CHECKS DONE failures=0". Failures are logged as "CHECK FAILED: ...".
public static class IcebergContentChecks
{
	private static int failures;

	private static void Check(bool ok, string what)
	{
		Debug.Log((ok ? "CHECK OK: " : "CHECK FAILED: ") + what);
		if (!ok) failures++;
	}

	private static bool Throws(Action action)
	{
		try { action(); return false; } catch (Exception) { return true; }
	}

	public static void Run()
	{
		try
		{
			ContentMode();
		}
		catch (Exception e)
		{
			Debug.LogException(e);
			failures++;
		}
		Debug.Log("CHECKS DONE failures=" + failures);
		EditorApplication.Exit(failures == 0 ? 0 : 1);
	}

	// client_info records which kind of build this is; only the exact word "online" means Online.
	private static void ContentMode()
	{
		ClientInfo info = ScriptableObject.CreateInstance<ClientInfo>();
		try
		{
			Check(string.IsNullOrEmpty(info.ContentMode), "a fresh client_info has no content mode");
			Check(!ClientInfo.IsOnlineMode(info.ContentMode), "an empty content mode is Offline");
			GenerateAddressables.StampClientInfo(new SerializedObject(info), "standalonelinux64", "1.17.2.1", "online");
			Check(info.ContentMode == "online", "stamping online sets contentMode online");
			Check(ClientInfo.IsOnlineMode(info.ContentMode), "online is Online");
			GenerateAddressables.StampClientInfo(new SerializedObject(info), "standalonelinux64", "1.17.2", "offline");
			Check(info.ContentMode == "offline", "stamping offline sets contentMode offline");
			Check(!ClientInfo.IsOnlineMode("Online") && !ClientInfo.IsOnlineMode("offline") && !ClientInfo.IsOnlineMode(null), "only the exact word online is Online");
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(info);
		}
	}
}
