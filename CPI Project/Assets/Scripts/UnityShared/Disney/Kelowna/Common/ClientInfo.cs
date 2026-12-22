using System;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Disney.Kelowna.Common
{
	[AutoStaticsCleanup]
	public partial class ClientInfo : ScriptableObject
	{
		public const string CLIENT_INFO_RUNTIME_PATH = "Configuration/client_info";

		public const string CLIENT_INFO_EDITOR_PATH = "Assets/Generated/Resources/Configuration/client_info.asset";

		public string ClientVersion;

		public string BuildVersion;

		public string Changelist;

		public string[] GameAssemblyNames;

		public string Platform;

		public string BuildTargetGroup;

		public string BuildPhase;

		// "online" for an Online build (non-core content streams from the CDN); empty or anything else is Offline.
		public string ContentMode;

		// Online builds only: the server this build talks to (see BakedServer), and whether the debug menu (Tweaker) is in it.
		public string ServerUrl;

		public bool DebugMenu;

		private static ClientInfo instance;

		public string BuildTargetGroupWithPhase
		{
			get
			{
				return string.Format("{0}-{1}", BuildTargetGroup, BuildPhase);
			}
		}

		public static ClientInfo Instance
		{
			get
			{
				if (instance == null)
				{
					instance = Resources.Load<ClientInfo>("Configuration/client_info");
				}
				return instance;
			}
		}

		// A release Online build (server baked in, debug menu left out by Ship) has no debug menu; every other build keeps
		// today's behaviour.
		public static bool DebugMenuAllowed(ClientInfo info)
		{
			return info == null || !IsOnlineMode(info.ContentMode) || string.IsNullOrEmpty(info.ServerUrl) || info.DebugMenu;
		}

		public static bool IsOnlineMode(string contentMode)
		{
			return contentMode == "online";
		}

		public static bool IsOnlineBuild
		{
			get
			{
				return Instance != null && IsOnlineMode(Instance.ContentMode);
			}
		}

		public static string GetClientVersionStr()
		{
			return Instance.ClientVersion;
		}

		public static Version ParseClientVersion(string clientVersionString)
		{
			clientVersionString = clientVersionString.Replace("v", string.Empty);
			return new Version(clientVersionString);
		}
	}
}
