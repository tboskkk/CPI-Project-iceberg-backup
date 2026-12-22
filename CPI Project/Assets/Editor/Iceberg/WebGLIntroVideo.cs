using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// WebGL plays video only from a URL, so the game asks for StreamingAssets/IntroVideo/IntroVideo.webm.
// Other platforms play the copy in Resources, so the file is added to web builds alone. That Resources copy would only be
// dead weight in the first download of a web build: LeaveOut takes it out of Resources while the player is built.
public class WebGLIntroVideo : IPostprocessBuildWithReport
{
	public const string Folder = "Assets/Game/Resources/IntroVideo";
	public const string Aside = "Assets/Game/IntroVideoAside";
	private const string FileName = "IntroVideo.webm";

	public int callbackOrder { get { return 0; } }

	public void OnPostprocessBuild(BuildReport report)
	{
		if (report.summary.platform != BuildTarget.WebGL)
		{
			return;
		}
		string folder = Path.Combine(report.summary.outputPath, "StreamingAssets", "IntroVideo");
		Directory.CreateDirectory(folder);
		File.Copy(Path.Combine(AssetDatabase.IsValidFolder(Aside) ? Aside : Folder, FileName), Path.Combine(folder, FileName), true);
	}

	// Null, which a using block accepts, for any other platform.
	public static IDisposable LeaveOut(BuildTarget target)
	{
		if (target != BuildTarget.WebGL)
		{
			return null;
		}
		Move(Folder, Aside);
		return new PutBack();
	}

	private sealed class PutBack : IDisposable
	{
		public void Dispose()
		{
			if (AssetDatabase.IsValidFolder(Aside))
			{
				Move(Aside, Folder);
			}
		}
	}

	private static void Move(string from, string to)
	{
		string error = AssetDatabase.MoveAsset(from, to);
		if (!string.IsNullOrEmpty(error))
		{
			throw new InvalidOperationException("Could not move the intro video from " + from + " to " + to + ": " + error);
		}
	}

	// An editor closed in the middle of a web build leaves the video aside: put it back the next time the project opens.
	[InitializeOnLoadMethod]
	private static void PutBackAfterCrash()
	{
		EditorApplication.delayCall += delegate
		{
			if (!BuildPipeline.isBuildingPlayer && AssetDatabase.IsValidFolder(Aside) && !AssetDatabase.IsValidFolder(Folder))
			{
				Debug.LogWarning("A web build was interrupted: putting the intro video back in " + Folder);
				Move(Aside, Folder);
			}
		};
	}
}
