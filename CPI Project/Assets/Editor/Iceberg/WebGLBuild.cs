using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

// A headless desktop WebGL build, the same steps as Build > Other Platforms > WebGL: every pack in StreamingAssets
// (offline content), then the player. Reuses Unity's build caches.
//   Unity -batchmode -nographics -quit -buildTarget WebGL -projectPath <proj> -executeMethod WebGLBuild.Run
// RunBrotli does the same with Brotli instead of gzip: a smaller download that needs HTTPS and a server setting.
// Writes the site to $WEBGL_OUT (default /io/out/webgl) and sizes to build-report.txt beside it.
public static class WebGLBuild
{
	private const string DefaultOut = "/io/out/webgl";
	private const int LargestAssets = 60;

	public static void Run()
	{
		Build(false);
	}

	public static void RunBrotli()
	{
		Build(true);
	}

	private static void Build(bool brotli)
	{
		if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL)
		{
			throw new InvalidOperationException("The build target is " + EditorUserBuildSettings.activeBuildTarget + ": start Unity with -buildTarget WebGL.");
		}
		string site = Environment.GetEnvironmentVariable("WEBGL_OUT");
		site = Path.GetFullPath(string.IsNullOrEmpty(site) ? DefaultOut : site);
		using (ProjectStateGuard.Snapshot())
		using (WebGLCompression.For(BuildTarget.WebGL, brotli))
		{
			DateTime started = DateTime.UtcNow;
			GenerateAddressables.Build("offline");
			Debug.Log("WEBGL packs built in " + (int)(DateTime.UtcNow - started).TotalSeconds + "s");

			BuildReport report;
			using (WebGLIntroVideo.LeaveOut(BuildTarget.WebGL))
			using (WebGLMeshData.LeaveOutUnused(BuildTarget.WebGL))
			{
				report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
				{
					scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray(),
					locationPathName = site,
					target = BuildTarget.WebGL,
					targetGroup = BuildTargetGroup.WebGL,
					options = BuildOptions.None
				});
			}
			WriteReport(report, Path.Combine(Path.GetDirectoryName(site), "build-report.txt"));
			if (report.summary.result != BuildResult.Succeeded)
			{
				throw new InvalidOperationException("The WebGL build " + report.summary.result + " with " + report.summary.totalErrors + " errors.");
			}
		}
		MoveToDesktopFolder(site);
		WebGLBuildCheck.Check(site, Path.Combine(site, "BuildDesktop"));
		Debug.Log("WEBGL BUILD DONE " + site);
	}

	// Unity writes the player to Build/, but the page template loads it from BuildDesktop/, on phones too.
	private static void MoveToDesktopFolder(string site)
	{
		string built = Path.Combine(site, "Build");
		string desktop = Path.Combine(site, "BuildDesktop");
		if (!Directory.Exists(built))
		{
			throw new DirectoryNotFoundException("Unity wrote no Build folder in " + site);
		}
		if (Directory.Exists(desktop))
		{
			Directory.Delete(desktop, true);
		}
		Directory.Move(built, desktop);
	}

	private static void WriteReport(BuildReport report, string path)
	{
		StringBuilder text = new StringBuilder();
		text.AppendLine("result: " + report.summary.result + ", errors: " + report.summary.totalErrors + ", warnings: " + report.summary.totalWarnings);
		text.AppendLine("player time: " + (int)report.summary.totalTime.TotalSeconds + "s, size: " + Mb(report.summary.totalSize));
		foreach (BuildStep step in report.steps)
		{
			foreach (BuildStepMessage message in step.messages.Where(m => m.type == LogType.Error || m.type == LogType.Exception))
			{
				text.AppendLine("ERROR [" + step.name + "] " + message.content);
			}
		}
		List<PackedAssetInfo> assets = report.packedAssets.SelectMany(packed => packed.contents).ToList();
		text.AppendLine().AppendLine("== embedded, by type (uncompressed)");
		foreach (var type in assets.GroupBy(a => a.type.Name).Select(g => (g.Key, size: g.Sum(a => (long)a.packedSize))).OrderByDescending(g => g.size).Take(20))
		{
			text.AppendLine(Mb((ulong)type.size) + "  " + type.Key);
		}
		text.AppendLine().AppendLine("== largest embedded assets (uncompressed)");
		foreach (var asset in assets.GroupBy(a => a.sourceAssetPath).Select(g => (g.Key, size: g.Sum(a => (long)a.packedSize))).OrderByDescending(g => g.size).Take(LargestAssets))
		{
			text.AppendLine(Mb((ulong)asset.size) + "  " + asset.Key);
		}
		File.WriteAllText(path, text.ToString());
	}

	private static string Mb(ulong bytes)
	{
		return (bytes / 1048576.0).ToString("0.0") + " MB";
	}
}
