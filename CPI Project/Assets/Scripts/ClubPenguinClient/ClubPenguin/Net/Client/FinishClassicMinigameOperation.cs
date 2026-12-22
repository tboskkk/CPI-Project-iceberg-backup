using ClubPenguin.Net.Client.Mappers;
using ClubPenguin.Net.Domain;
using hg.ApiWebKit.core.attributes;
using hg.ApiWebKit.mappers;
using System;

namespace ClubPenguin.Net.Client
{
	/// <summary>Ends a classic minigame and pays its coins. Safe to repeat: a ticket pays once. Online only: offline, coins go through RewardService.QA_SetReward.</summary>
	[HttpPOST]
	[HttpAccept("application/json")]
	[HttpBasicAuthorization("cp-api-username", "cp-api-password")]
	[HttpPath("cp-api-base-uri", "/minigame/v1/classic/finish")]
	[HttpContentType("application/json")]
	public class FinishClassicMinigameOperation : CPAPIHttpOperation
	{
		[HttpRequestJsonBody]
		public ClassicMinigameFinishRequest RequestBody;

		[HttpResponseJsonBody]
		public ClassicMinigameFinishResponse ResponseBody;

		public FinishClassicMinigameOperation(ClassicMinigameFinishRequest request)
		{
			RequestBody = request;
		}

		protected override void PerformOfflineAction(OfflineDatabase offlineDatabase, IOfflineDefinitionLoader offlineDefinitions)
		{
			throw new NotSupportedException("Classic minigame tickets are online only.");
		}

		protected override void SetOfflineData(OfflineDatabase offlineDatabase, IOfflineDefinitionLoader offlineDefinitions)
		{
			ClubPenguin.Net.Offline.PlayerAssets value = offlineDatabase.Read<ClubPenguin.Net.Offline.PlayerAssets>();
			value.Assets = ResponseBody.assets;
			offlineDatabase.Write(value);
		}
	}
}
