using Disney.Kelowna.Common;
using Disney.LaunchPadFramework;
using System.Collections;
using UnityEngine;

namespace ClubPenguin
{
	// The launch step of an Online build: after the content system is up, download the packs the server lists as required
	// (iceberg.json) behind an "Updating content" screen. A failed download offers Retry or Continue. An Offline build, a server
	// with no list, an unreadable list or nothing left to download all pass straight through.
	[RequireComponent(typeof(InitContentSystemAction))]
	public class InitContentPacksAction : InitActionComponent
	{
		public override bool HasSecondPass
		{
			get
			{
				return false;
			}
		}

		public override bool HasCompletedPass
		{
			get
			{
				return false;
			}
		}

		public override IEnumerator PerformFirstPass()
		{
			if (!ClientInfo.IsOnlineBuild)
			{
				yield break;
			}
			string[] required = new string[0];
			yield return ContentPacks.FetchRequired(packs => required = packs);
			if (required.Length == 0)
			{
				yield break;
			}
			long bytes = 0L;
			yield return ContentPacks.SizeOf(required, size => bytes = size);
			if (bytes <= 0)
			{
				yield break;
			}
			ContentUpdateFlow flow = new ContentUpdateFlow(() => ContentPacks.Download(required));
			ContentUpdateOverlay overlay = ContentUpdateOverlay.Create();
			overlay.OnRetry = flow.Retry;
			overlay.OnContinue = flow.Continue;
			flow.Begin();
			while (flow.Current != ContentUpdateFlow.State.Done)
			{
				flow.Tick();
				overlay.Refresh(flow);
				yield return null;
			}
			overlay.Close();
		}
	}
}
