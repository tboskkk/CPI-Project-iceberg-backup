using ClubPenguin.Net.Domain;

namespace ClubPenguin.Net.Client
{
	public class MinigameApi
	{
		private ClubPenguinClient clubPenguinClient;

		public MinigameApi(ClubPenguinClient clubPenguinClient)
		{
			this.clubPenguinClient = clubPenguinClient;
		}

		public APICall<FishingCastOperation> FishingCast(SignedResponse<InWorldState> state)
		{
			FishingCastOperation operation = new FishingCastOperation(state);
			return new APICall<FishingCastOperation>(clubPenguinClient, operation);
		}

		public APICall<FishingCatchOperation> FishingCatch(SignedResponse<FishingResult> fish, string winningRewardName)
		{
			FishingCatchOperation operation = new FishingCatchOperation(request: new FishingCatchRequest(fish, winningRewardName), clubPenguinClient: clubPenguinClient);
			return new APICall<FishingCatchOperation>(clubPenguinClient, operation);
		}

		public APICall<GetClassicDoubleGameOperation> GetClassicDoubleGame()
		{
			return new APICall<GetClassicDoubleGameOperation>(clubPenguinClient, new GetClassicDoubleGameOperation());
		}

		public APICall<StartClassicMinigameOperation> StartClassicMinigame(string game)
		{
			StartClassicMinigameOperation operation = new StartClassicMinigameOperation(new ClassicMinigameStartRequest { game = game });
			return new APICall<StartClassicMinigameOperation>(clubPenguinClient, operation);
		}

		public APICall<FinishClassicMinigameOperation> FinishClassicMinigame(string ticket, string game, int coins)
		{
			FinishClassicMinigameOperation operation = new FinishClassicMinigameOperation(new ClassicMinigameFinishRequest { ticket = ticket, game = game, coins = coins });
			return new APICall<FinishClassicMinigameOperation>(clubPenguinClient, operation);
		}
	}
}
