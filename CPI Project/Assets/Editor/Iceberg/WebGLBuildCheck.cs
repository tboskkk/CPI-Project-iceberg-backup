using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;

// Opens a finished web build and reads the content manifest the game will really use, instead of the file in the project:
// the title screen must be the landscape one, or the portrait one on phones, and the packs of both must be on the site.
//   Unity -batchmode -nographics -quit -buildTarget WebGL -projectPath <proj> -executeMethod WebGLBuildCheck.Run
// checks the site in $WEBGL_OUT (default /io/out/webgl). Every web build runs it too.
public static class WebGLBuildCheck
{
	private const string Platform = "webgl";
	private const string PackFolder = "assetbundles/generated/webgl/";
	private const string DataHeader = "UnityWebData1.0\0";
	private const int LongestLine = 4096;

	public static void Run()
	{
		string site = Environment.GetEnvironmentVariable("WEBGL_OUT");
		site = Path.GetFullPath(string.IsNullOrEmpty(site) ? "/io/out/webgl" : site);
		Check(site, Path.Combine(site, "BuildDesktop"));
	}

	public static void Check(string site, string gameFolder)
	{
		CheckNames(site, gameFolder);
		List<string> manifest = ReadManifest(gameFolder);
		AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.GetSettings(true);
		List<string> problems = ManifestOrientation.Problems(manifest, settings, Platform);
		problems.AddRange(ManifestOrientation.WebPhoneProblems(manifest, settings));
		string packs = Path.Combine(site, "StreamingAssets", "assetbundles", "generated", Platform);
		foreach (string line in ManifestOrientation.Expected(settings, Platform).Values.Concat(ManifestOrientation.ExpectedOnWebPhone(settings).Values))
		{
			string pack = line.Substring(line.IndexOf(PackFolder, StringComparison.Ordinal) + PackFolder.Length).Split('&')[0];
			if (!Directory.Exists(packs) || Directory.GetFiles(packs, pack + "_assets_*.bundle").Length != 1)
			{
				problems.Add("not one file on the site for pack " + pack);
			}
		}
		if (problems.Count > 0)
		{
			throw new InvalidOperationException("The web build in " + site + " would show the wrong title screen:\n" + string.Join("\n", problems));
		}
		UnityEngine.Debug.Log("WEBGL BUILD CHECK passed: " + manifest.Count + " manifest lines read from the build, landscape title screen, portrait one for phones, and the packs of both present");
	}

	// Browsers keep the big program files for good, so each needs a hash in its name, and the page must ask for these ones.
	private static void CheckNames(string site, string gameFolder)
	{
		string page = File.ReadAllText(Path.Combine(site, "index.html"));
		foreach (string kind in new[] { ".data", ".framework.js", ".wasm" })
		{
			string[] files = Directory.GetFiles(gameFolder, "*" + kind + "*").Select(Path.GetFileName).ToArray();
			if (files.Length != 1 || !Regex.IsMatch(files[0], "^[0-9a-f]{32}\\.") || !page.Contains(files[0]))
			{
				throw new InvalidOperationException("Expected one " + kind + " file with a hash in its name, asked for by index.html, found: " + string.Join(", ", files));
			}
		}
	}

	private static List<string> ReadManifest(string gameFolder)
	{
		string[] data = Directory.GetFiles(gameFolder, "*.data*");
		if (data.Length != 1)
		{
			throw new InvalidOperationException("Expected one .data file in " + gameFolder + ", found " + data.Length);
		}
		string temp = Path.Combine(Path.GetTempPath(), "iceberg-webgl-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(temp);
		try
		{
			string archive = Path.Combine(temp, "data.unity3d");
			ExtractArchive(data[0], archive);
			Unpack(archive);
			List<string> manifest = Directory.GetFiles(temp, "resources.assets", SearchOption.AllDirectories).SelectMany(ManifestLines).ToList();
			if (manifest.Count == 0)
			{
				throw new InvalidOperationException("No content manifest found in " + data[0]);
			}
			return manifest;
		}
		finally
		{
			Directory.Delete(temp, true);
		}
	}

	// The .data file is a small table of contents followed by the files, compressed as a whole.
	private static void ExtractArchive(string path, string target)
	{
		using (Stream stream = OpenData(path))
		using (BinaryReader reader = new BinaryReader(stream))
		{
			if (Encoding.ASCII.GetString(reader.ReadBytes(DataHeader.Length)) != DataHeader)
			{
				throw new InvalidDataException("Not a Unity web data file: " + path);
			}
			long position = DataHeader.Length + 4;
			uint headerEnd = reader.ReadUInt32();
			while (position < headerEnd)
			{
				uint offset = reader.ReadUInt32();
				uint size = reader.ReadUInt32();
				byte[] name = reader.ReadBytes(reader.ReadInt32());
				position += 12 + name.Length;
				if (Encoding.UTF8.GetString(name) == "data.unity3d")
				{
					Copy(stream, offset - position, null);
					using (FileStream output = File.Create(target))
					{
						Copy(stream, size, output);
					}
					return;
				}
			}
		}
		throw new InvalidDataException("No data.unity3d in " + path);
	}

	private static Stream OpenData(string path)
	{
		byte[] start = new byte[2];
		using (FileStream file = File.OpenRead(path))
		{
			file.Read(start, 0, start.Length);
		}
		FileStream data = File.OpenRead(path);
		if (start[0] == 0x1f && start[1] == 0x8b)
		{
			return new GZipStream(data, CompressionMode.Decompress);
		}
		return start[0] == DataHeader[0] && start[1] == DataHeader[1] ? (Stream)data : new BrotliStream(data, CompressionMode.Decompress);
	}

	private static void Copy(Stream from, long count, Stream to)
	{
		byte[] buffer = new byte[1 << 20];
		while (count > 0)
		{
			int read = from.Read(buffer, 0, (int)Math.Min(buffer.Length, count));
			if (read == 0)
			{
				throw new EndOfStreamException("The web data file ends too early");
			}
			if (to != null)
			{
				to.Write(buffer, 0, read);
			}
			count -= read;
		}
	}

	// Unity's own tool, so it always knows this editor's archive format.
	private static void Unpack(string archive)
	{
		string tool = Path.Combine(EditorApplication.applicationContentsPath, "Tools", UnityEngine.Application.platform == UnityEngine.RuntimePlatform.WindowsEditor ? "WebExtract.exe" : "WebExtract");
		if (!File.Exists(tool))
		{
			throw new FileNotFoundException("Unity's WebExtract tool was not found", tool);
		}
		using (Process process = Process.Start(new ProcessStartInfo(tool, "\"" + archive + "\"") { UseShellExecute = false, CreateNoWindow = true }))
		{
			process.WaitForExit();
			if (process.ExitCode != 0)
			{
				throw new InvalidOperationException("WebExtract failed with exit code " + process.ExitCode);
			}
		}
	}

	private static List<string> ManifestLines(string path)
	{
		byte[] bytes = File.ReadAllBytes(path);
		List<string> lines = new List<string>();
		foreach (string prefix in new[] { "asset:", "bundle:" })
		{
			byte[] needle = Encoding.ASCII.GetBytes(prefix);
			int at = 0;
			while (true)
			{
				int found = bytes.AsSpan(at).IndexOf(needle);
				if (found < 0)
				{
					break;
				}
				at += found;
				int length = bytes.AsSpan(at, Math.Min(LongestLine, bytes.Length - at)).IndexOf((byte)'\n');
				// The .json copy of the manifest has its lines in quotes.
				if (length > 0 && (at == 0 || bytes[at - 1] != '"'))
				{
					string line = Encoding.UTF8.GetString(bytes, at, length).TrimEnd('\r');
					if (line.Contains(prefix == "asset:" ? "?dl=" : "?d="))
					{
						lines.Add(line);
					}
				}
				at += needle.Length;
			}
		}
		return lines;
	}
}
