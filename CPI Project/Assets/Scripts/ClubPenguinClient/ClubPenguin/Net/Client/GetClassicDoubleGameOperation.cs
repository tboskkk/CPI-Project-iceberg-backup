using ClubPenguin.Net.Client.Mappers;
using ClubPenguin.Net.Domain;
using hg.ApiWebKit.core.attributes;
using hg.ApiWebKit.mappers;
using System;

namespace ClubPenguin.Net.Client
{
	/// <summary>Asks which classic minigame pays double today. Online only: offline, coins go through RewardService.QA_SetReward.</summary>
	[HttpGET]
	[HttpAccept("application/json")]
	[HttpBasicAuthorization("cp-api-username", "cp-api-password")]
	[HttpPath("cp-api-base-uri", "/minigame/v1/classic/double")]
	[HttpContentType("application/json")]
	public class GetClassicDoubleGameOperation : CPAPIHttpOperation
	{
		[HttpResponseJsonBody]
		public ClassicDoubleGameResponse ResponseBody;

		protected override void PerformOfflineAction(OfflineDatabase offlineDatabase, IOfflineDefinitionLoader offlineDefinitions)
		{
			throw new NotSupportedException("Classic minigame tickets are online only.");
		}
	}
}
