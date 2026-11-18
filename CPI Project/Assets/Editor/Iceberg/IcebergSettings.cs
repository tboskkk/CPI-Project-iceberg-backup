using System.IO;
using UnityEditor;
using UnityEngine;

// Where this machine uploads to. Stored in EditorPrefs only: never in the repo, never in a process argument or a log.
// For headless and CI runs the environment variables ICEBERG_SERVER_URL, ICEBERG_UPLOAD_TOKEN and ICEBERG_UPLOADER win
// over the prefs (and are never saved to them).
public static class IcebergSettings
{
	private const string UrlKey = "Iceberg.ServerUrl";
	private const string TokenKey = "Iceberg.UploadToken";
	private const string UploaderKey = "Iceberg.UploaderPath";

	public static string ServerUrl
	{
		get { return FromEnvironment("ICEBERG_SERVER_URL")?.Trim().TrimEnd('/') ?? EditorPrefs.GetString(UrlKey, ""); }
		set { EditorPrefs.SetString(UrlKey, (value ?? "").Trim().TrimEnd('/')); }
	}

	public static string Token
	{
		get { return FromEnvironment("ICEBERG_UPLOAD_TOKEN")?.Trim() ?? EditorPrefs.GetString(TokenKey, ""); }
		set { EditorPrefs.SetString(TokenKey, (value ?? "").Trim()); }
	}

	// tools/cdn-upload.ts in the iceberg server repo (needs bun). Defaults to ~/Desktop/cpi-private-server-release if it is there.
	public static string UploaderPath
	{
		get
		{
			string saved = FromEnvironment("ICEBERG_UPLOADER") ?? EditorPrefs.GetString(UploaderKey, "");
			if (saved.Length > 0)
			{
				return saved;
			}
			string guess = Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile), "Desktop", "cpi-private-server-release", "tools", "cdn-upload.ts");
			return File.Exists(guess) ? guess : "";
		}
		set { EditorPrefs.SetString(UploaderKey, (value ?? "").Trim()); }
	}

	private static string FromEnvironment(string name)
	{
		string value = System.Environment.GetEnvironmentVariable(name);
		return string.IsNullOrWhiteSpace(value) ? null : value;
	}

	[MenuItem("Iceberg/Server Settings")]
	private static void Open()
	{
		EditorWindow.GetWindow<IcebergSettingsWindow>("Iceberg Server Settings").Show();
	}
}

public sealed class IcebergSettingsWindow : EditorWindow
{
	private string url;
	private string token = "";
	private string uploader;

	private void OnEnable()
	{
		url = IcebergSettings.ServerUrl;
		uploader = IcebergSettings.UploaderPath;
	}

	private void OnGUI()
	{
		EditorGUILayout.HelpBox("Stored on this machine only (EditorPrefs). Nothing here is written to the project.", MessageType.Info);
		url = EditorGUILayout.TextField("Server URL", url);
		token = EditorGUILayout.PasswordField("Upload token", token);
		EditorGUILayout.LabelField("Token", IcebergSettings.Token.Length > 0 ? "set (leave the field empty to keep it)" : "not set");
		uploader = EditorGUILayout.TextField("cdn-upload.ts", uploader);
		if (GUILayout.Button("Save"))
		{
			IcebergSettings.ServerUrl = url;
			if (token.Length > 0)
			{
				IcebergSettings.Token = token;
				token = "";
			}
			IcebergSettings.UploaderPath = uploader;
		}
	}
}
