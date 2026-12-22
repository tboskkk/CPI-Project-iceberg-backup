using ClubPenguin.Net.Client.Mappers;
using ClubPenguin.Net.Domain;
using hg.ApiWebKit.core.attributes;
using hg.ApiWebKit.mappers;
using System;

namespace ClubPenguin.Net.Client
{
	/// <summary>Starts a classic minigame and gets its one-time ticket. Online only: offline, coins go through RewardService.QA_SetReward.</summary>
	[HttpPOST]
	[HttpAccept("application/json")]
	[HttpBasicAuthorization("cp-api-username", "cp-api-password")]
	[HttpPath("cp-api-base-uri", "/minigame/v1/classic/start")]
	[HttpContentType("application/json")]
	public class StartClassicMinigameOperation : CPAPIHttpOperation
	{
		[HttpRequestJsonBody]
		public ClassicMinigameStartRequest RequestBody;

		[HttpResponseJsonBody]
		public ClassicMinigameStartResponse ResponseBody;

		public StartClassicMinigameOperation(ClassicMinigameStartRequest request)
		{
			RequestBody = request;
		}

		protected override void PerformOfflineAction(OfflineDatabase offlineDatabase, IOfflineDefinitionLoader offlineDefinitions)
		{
			throw new NotSupportedException("Classic minigame tickets are online only.");
		}
	}
}
