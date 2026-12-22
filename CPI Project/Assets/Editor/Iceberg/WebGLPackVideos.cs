using System;
using System.Collections.Generic;
using System.Linq;
using Disney.Kelowna.Common;
using UnityEditor;
using UnityEngine;
using UnityEngine.Video;

// Web builds play the minigames' videos from files (see WebGLMinigameVideos), so the clips would only add dead weight to the
// web packs. A pack holds whatever its MinigameAssetList refers to: this takes the clips off the lists while web packs are
// built, and Dispose puts the list files back as they were. Every web build of the packs needs it, content updates included:
// they compare the lists with what the base was built from.
public sealed class WebGLPackVideos : IDisposable
{
	private readonly ProjectStateGuard guard;

	private WebGLPackVideos()
	{
		List<MinigameAssetList> lists = MinigameAssetLists.Games.Select(game => AssetDatabase.LoadAssetAtPath<MinigameAssetList>(MinigameAssetLists.ListPath(game))).Where(list => list != null && list.Items.Any(IsVideo)).ToList();
		if (lists.Count == 0)
		{
			return;
		}
		guard = ProjectStateGuard.Snapshot(lists.Select(AssetDatabase.GetAssetPath).ToArray());
		foreach (MinigameAssetList list in lists)
		{
			int removed = list.Items.RemoveAll(IsVideo);
			EditorUtility.SetDirty(list);
			AssetDatabase.SaveAssetIfDirty(list);
			Debug.Log("Left " + removed + " video(s) out of the web pack of " + list.name);
		}
	}

	// Null, which a using block accepts, for any other platform.
	public static WebGLPackVideos LeaveOut(BuildTarget target)
	{
		return target == BuildTarget.WebGL ? new WebGLPackVideos() : null;
	}

	private static bool IsVideo(MinigameAssetList.Item item)
	{
		return item.Assets.Length > 0 && item.Assets.All(asset => asset is VideoClip);
	}

	public void Dispose()
	{
		if (guard != null)
		{
			guard.Dispose();
		}
	}
}
