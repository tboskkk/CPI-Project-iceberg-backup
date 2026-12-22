using System;
using UnityEditor;

// Brotli makes the first download of a web build smaller than gzip, but browsers only accept it over HTTPS and the server
// has to label the files (see DevAssets/Web-Hosting.md). So it is a choice per build: the project setting stays gzip.
public static class WebGLCompression
{
	private const string PrefKey = "CPI.ClientBuild.WebGLBrotli";

	// The "Brotli Compression" box in the Client Build window, remembered on this computer only.
	public static bool UseBrotli
	{
		get { return EditorPrefs.GetBool(PrefKey, false); }
		set { EditorPrefs.SetBool(PrefKey, value); }
	}

	// Builds with Brotli inside the using block and puts the project setting back after it. Null, which a using block accepts,
	// when the build isn't for the web or keeps the project's setting.
	public static IDisposable For(BuildTarget target, bool brotli)
	{
		return target == BuildTarget.WebGL && brotli ? new BrotliBuild() : null;
	}

	private sealed class BrotliBuild : IDisposable
	{
		private readonly WebGLCompressionFormat format = PlayerSettings.WebGL.compressionFormat;
		private readonly bool fallback = PlayerSettings.WebGL.decompressionFallback;

		public BrotliBuild()
		{
			PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
			// The page can then unpack the files itself, slowly, on a server that doesn't label them.
			PlayerSettings.WebGL.decompressionFallback = true;
		}

		public void Dispose()
		{
			PlayerSettings.WebGL.compressionFormat = format;
			PlayerSettings.WebGL.decompressionFallback = fallback;
		}
	}
}
