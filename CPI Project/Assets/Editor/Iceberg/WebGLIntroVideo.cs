using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

// WebGL plays video only from a URL, so the game asks for StreamingAssets/IntroVideo/IntroVideo.webm.
// Other platforms play the copy in Resources, so the file is added to web builds alone.
public class WebGLIntroVideo : IPostprocessBuildWithReport
{
	private const string Source = "Assets/Game/Resources/IntroVideo/IntroVideo.webm";

	public int callbackOrder { get { return 0; } }

	public void OnPostprocessBuild(BuildReport report)
	{
		if (report.summary.platform != BuildTarget.WebGL)
		{
			return;
		}
		string folder = Path.Combine(report.summary.outputPath, "StreamingAssets", "IntroVideo");
		Directory.CreateDirectory(folder);
		File.Copy(Source, Path.Combine(folder, Path.GetFileName(Source)), true);
	}
}
