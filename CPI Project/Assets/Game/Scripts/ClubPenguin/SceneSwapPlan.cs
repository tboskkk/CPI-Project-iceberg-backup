using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disney.Kelowna.Common;

namespace ClubPenguin
{
	// The parts of a scene swap (igloo, lots): what stays, what unloads, what loads. A swap first prepares (downloads)
	// every new part, and only then unloads anything, so a part whose content can't be fetched leaves the player in the
	// scene they were in rather than in neither.
	public sealed class SceneSwapPlan
	{
		public sealed class Outcome
		{
			public bool Failed;
		}

		public bool HasCommon;
		public List<string> ToUnload;
		public List<string> ToLoad;

		public static SceneSwapPlan Compute(HashSet<string> currentParts, HashSet<string> targetParts)
		{
			HashSet<string> common = new HashSet<string>(currentParts);
			common.IntersectWith(targetParts);
			return new SceneSwapPlan
			{
				HasCommon = common.Count > 0,
				ToUnload = currentParts.Where(part => !common.Contains(part)).ToList(),
				ToLoad = targetParts.Where(part => !common.Contains(part)).ToList()
			};
		}

		public static IEnumerator PrepareThenUnload(SceneSwapPlan plan, Func<string, ContentSceneOperation> prepare, Func<string, IEnumerator> unload, Action<string, string> onFailed, Outcome outcome)
		{
			foreach (string part in plan.ToLoad)
			{
				ContentSceneOperation operation = prepare(part);
				yield return operation;
				if (operation.Failed)
				{
					outcome.Failed = true;
					onFailed(part, operation.Error);
					yield break;
				}
			}
			foreach (string part in plan.ToUnload)
			{
				yield return unload(part);
			}
		}
	}
}
