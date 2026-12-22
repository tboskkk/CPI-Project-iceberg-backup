using System.Collections.Generic;
using System.IO;
using System.Linq;
using MinigameFramework;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

// Browsers play video only from a URL, so a web build gets the minigames' videos as files next to the page, in
// StreamingAssets/MinigameVideos, under the paths MinigameVideo asks for. Other platforms play the clips in the packs.
public class WebGLMinigameVideos : IPostprocessBuildWithReport
{
	public int callbackOrder { get { return 0; } }

	public void OnPostprocessBuild(BuildReport report)
	{
		if (report.summary.platform == BuildTarget.WebGL)
		{
			CopyTo(Path.Combine(report.summary.outputPath, "StreamingAssets"));
		}
	}

	public static List<string> Sources()
	{
		return AssetDatabase.FindAssets("t:VideoClip", new[] { MinigameAssetLists.Root }).Select(AssetDatabase.GUIDToAssetPath).Distinct().OrderBy(path => path, System.StringComparer.Ordinal).ToList();
	}

	public static void CopyTo(string streamingAssets)
	{
		foreach (string source in Sources())
		{
			string file = MinigameVideo.WebUrl(streamingAssets, Path.ChangeExtension(source.Substring(MinigameAssetLists.Root.Length + 1), null));
			Directory.CreateDirectory(Path.GetDirectoryName(file));
			File.Copy(source, file, true);
		}
	}
}
