using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Iceberg/Ship Client Build: one window to build Online or Offline players for the installed platforms and, for Online,
// upload the base content. The headless twin is IcebergBuild.ShipFromArgs (same inputs, see ShipArgs).
public sealed class ShipClientBuildWindow : EditorWindow
{
	private bool online = true;
	private bool upload;
	// Not remembered: every ship decides again whether the debug menu goes in.
	private bool debugMenu;
	// The player's server (baked into Online builds); remembered on this machine.
	private const string PlayerServerUrlKey = "Iceberg.PlayerServerUrl";
	private string outDir;
	private string[] installed;
	private bool[] selected;
	private string[] refusals = new string[0];

	[MenuItem("Iceberg/Ship Client Build")]
	private static void Open()
	{
		GetWindow<ShipClientBuildWindow>("Ship Client Build").Show();
	}

	private void OnEnable()
	{
		installed = ShipJob.InstalledPlatforms();
		selected = installed.Select(p => p == EditorUserBuildSettings.activeBuildTarget.ToString()).ToArray();
		RefreshOutDir();
	}

	private void RefreshOutDir()
	{
		string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
		outDir = Path.Combine(home, "src", "CPI-Build-" + (online ? "online" : "offline") + "-" + PlayerSettings.bundleVersion);
	}

	private void OnGUI()
	{
		bool running = File.Exists(ShipJob.JobPath);
		EditorGUILayout.LabelField("Version", PlayerSettings.bundleVersion);
		using (new EditorGUI.DisabledScope(running))
		{
			bool wasOnline = online;
			online = GUILayout.Toolbar(online ? 0 : 1, new[] { "Online", "Offline" }) == 0;
			if (wasOnline != online) RefreshOutDir();
			for (int i = 0; i < installed.Length; i++)
			{
				selected[i] = EditorGUILayout.ToggleLeft(installed[i], selected[i]);
			}
			outDir = EditorGUILayout.TextField("Output folder", outDir);
			if (online)
			{
				string url = EditorGUILayout.TextField("Server URL", EditorPrefs.GetString(PlayerServerUrlKey, ""));
				EditorPrefs.SetString(PlayerServerUrlKey, url.Trim());
				debugMenu = EditorGUILayout.ToggleLeft("Include debug menu (allows an http:// server; never for a public release)", debugMenu);
			}
			using (new EditorGUI.DisabledScope(!online || string.IsNullOrEmpty(IcebergSettings.Token) || string.IsNullOrEmpty(IcebergSettings.ServerUrl)))
			{
				upload = EditorGUILayout.ToggleLeft("Upload base content" + (online && string.IsNullOrEmpty(IcebergSettings.Token) ? " (set the server URL and token in Iceberg > Server Settings first)" : ""), upload && online);
			}
			if (GUILayout.Button("Start"))
			{
				Start();
			}
		}
		if (running)
		{
			ShipJob job = ShipJob.Load();
			EditorGUILayout.HelpBox(job == null ? "A ship job is running." : "Shipping " + job.Mode + " " + job.Version + ": platform " + Math.Min(job.Index + 1, job.Platforms.Length) + " of " + job.Platforms.Length + " (" + job.Platforms[Math.Min(job.Index, job.Platforms.Length - 1)] + ").", MessageType.Info);
		}
		foreach (string refusal in refusals)
		{
			EditorGUILayout.HelpBox(refusal, MessageType.Error);
		}
	}

	private void Start()
	{
		string mode = online ? "online" : "offline";
		string[] platforms = installed.Where((p, i) => selected[i]).ToArray();
		if (platforms.Length == 0)
		{
			refusals = new[] { "Pick at least one platform." };
			return;
		}
		ShipArgs args = new ShipArgs { Mode = mode, Platforms = platforms, OutDir = outDir, Upload = upload && online, ServerUrl = online ? EditorPrefs.GetString(PlayerServerUrlKey, "") : null, DebugMenu = online && debugMenu };
		AssetDatabase.SaveAssets();
		refusals = ShipRunner.Refusals(args, ShipRunner.RepoRoot(), PlayerSettings.bundleVersion).ToArray();
		if (refusals.Length > 0)
		{
			return;
		}
		// Not inside OnGUI: a build there leaves GUILayout errors behind.
		EditorApplication.delayCall += () =>
		{
			try
			{
				ShipRunner.Begin(args);
			}
			catch (Exception e)
			{
				refusals = e.Message.Split('\n');
			}
			Repaint();
		};
		refusals = new[] { "Started: progress shows here, the summary is in the Console." };
	}
}
