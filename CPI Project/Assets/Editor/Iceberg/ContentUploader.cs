using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

public sealed class UploadResult
{
	public bool Ok;
	public string Error;
}

[Serializable]
public sealed class BaseInfo
{
	public string clientVersion;
	public string[] platforms;
}

[Serializable]
internal sealed class BasesResponse
{
	public BaseInfo[] bases;
}

// Talks to the iceberg web API's /cdn-upload/* routes. Uploads run tools/cdn-upload.ts with bun (the resumable, hashed
// uploader from Plan A); the token reaches it only as the environment variable ICEBERG_UPLOAD_TOKEN, and every line the
// tool prints is passed through Redact before it reaches a log.
public static class ContentUploader
{
	// ---- seams the checks replace ----
	internal static Func<(string url, string token, string uploader)> Settings = () => (IcebergSettings.ServerUrl, IcebergSettings.Token, IcebergSettings.UploaderPath);
	internal static Func<ProcessStartInfo, Action<string>, int> RunProcess = RunReal;

	public static ProcessStartInfo BuildStartInfo(string kind, string version, string releaseId, string folder, string server, string token, string uploader, string bun)
	{
		ProcessStartInfo info = new ProcessStartInfo(bun) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
		info.ArgumentList.Add(uploader);
		info.ArgumentList.Add(server);
		info.ArgumentList.Add(kind);
		info.ArgumentList.Add(version);
		if (kind == "release")
		{
			info.ArgumentList.Add(releaseId);
		}
		info.ArgumentList.Add(folder);
		info.Environment["ICEBERG_UPLOAD_TOKEN"] = token;
		return info;
	}

	// null for https, or http to this machine (the scratch server); anything else would send the token in the clear or isn't a URL.
	public static string UrlError(string url)
	{
		Uri uri;
		if (!Uri.TryCreate(url, UriKind.Absolute, out uri))
		{
			return "The server URL is not a valid URL: " + url;
		}
		if (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && (uri.IsLoopback || uri.Host == "localhost")))
		{
			return null;
		}
		return "The server URL must be https (or http to localhost): " + url;
	}

	public static string Redact(string line, string token)
	{
		return string.IsNullOrEmpty(token) ? line : line.Replace(token, "***");
	}

	// kind is "base" or "release"; folder holds one folder per Unity platform.
	public static UploadResult Upload(string kind, string version, string releaseId, string folder, Action<string> log)
	{
		var settings = Settings();
		if (string.IsNullOrEmpty(settings.url))
		{
			return new UploadResult { Error = "Set the server URL in Iceberg > Server Settings." };
		}
		if (UrlError(settings.url) != null)
		{
			return new UploadResult { Error = UrlError(settings.url) };
		}
		if (string.IsNullOrEmpty(settings.token))
		{
			return new UploadResult { Error = "Set the upload token in Iceberg > Server Settings (create one on the panel's CDN page)." };
		}
		if (string.IsNullOrEmpty(settings.uploader) || !File.Exists(settings.uploader))
		{
			return new UploadResult { Error = "The uploader (tools/cdn-upload.ts) was not found: set its path in Iceberg > Server Settings." };
		}
		ProcessStartInfo info = BuildStartInfo(kind, version, releaseId, folder, settings.url, settings.token, settings.uploader, FindBun());
		string last = "";
		int code = RunProcess(info, line =>
		{
			string safe = Redact(line, settings.token);
			last = safe;
			log(safe);
		});
		return code == 0 ? new UploadResult { Ok = true } : new UploadResult { Error = "The upload failed (exit " + code + "): " + last };
	}

	private static string FindBun()
	{
		string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
		string[] candidates = { Path.Combine(home, ".bun", "bin", "bun"), "/usr/local/bin/bun", "/usr/bin/bun" };
		foreach (string candidate in candidates)
		{
			if (File.Exists(candidate))
			{
				return candidate;
			}
		}
		return "bun";
	}

	private static int RunReal(ProcessStartInfo info, Action<string> line)
	{
		using (Process process = Process.Start(info))
		{
			process.OutputDataReceived += (s, e) => { if (e.Data != null) line(e.Data); };
			process.ErrorDataReceived += (s, e) => { if (e.Data != null) line(e.Data); };
			process.BeginOutputReadLine();
			process.BeginErrorReadLine();
			process.WaitForExit();
			return process.ExitCode;
		}
	}

	// Versions that have base content, with their platform folders. Throws with a readable message when the server says no.
	public static List<BaseInfo> ListBases()
	{
		string json = Get("/cdn-upload/bases", null);
		BasesResponse response = JsonUtility.FromJson<BasesResponse>(json);
		return new List<BaseInfo>(response != null && response.bases != null ? response.bases : new BaseInfo[0]);
	}

	// Saves a base's content_state.bin. Returns null on success, else the error.
	public static string DownloadState(string version, string platform, string destFile)
	{
		try
		{
			Get("/cdn-upload/state/" + UnityWebRequest.EscapeURL(version) + "/" + UnityWebRequest.EscapeURL(platform), destFile);
			return null;
		}
		catch (Exception e)
		{
			return e.Message;
		}
	}

	private static string Get(string path, string saveTo)
	{
		var settings = Settings();
		if (string.IsNullOrEmpty(settings.url) || string.IsNullOrEmpty(settings.token))
		{
			throw new InvalidOperationException("Set the server URL and upload token in Iceberg > Server Settings.");
		}
		if (UrlError(settings.url) != null)
		{
			throw new InvalidOperationException(UrlError(settings.url));
		}
		using (UnityWebRequest request = UnityWebRequest.Get(settings.url + path))
		{
			request.SetRequestHeader("Authorization", "Bearer " + settings.token);
			request.timeout = 30;
			request.redirectLimit = 0;
			request.SendWebRequest();
			while (!request.isDone)
			{
				System.Threading.Thread.Sleep(20);
			}
			if (request.result != UnityWebRequest.Result.Success)
			{
				throw new InvalidOperationException("The server said " + request.responseCode + " for " + path + (request.responseCode == 401 ? " (is the upload token right?)" : ""));
			}
			if (saveTo != null)
			{
				File.WriteAllBytes(saveTo, request.downloadHandler.data);
			}
			return request.downloadHandler.text;
		}
	}
}
