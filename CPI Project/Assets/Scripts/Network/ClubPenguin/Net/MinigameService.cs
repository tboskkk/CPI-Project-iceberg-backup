using ClubPenguin.Net.Client;
using ClubPenguin.Net.Domain;
using Disney.LaunchPadFramework;
using Disney.MobileNetwork;
using hg.ApiWebKit.core.http;
using System;

namespace ClubPenguin.Net
{
	internal class MinigameService : BaseNetworkService, IMinigameService, INetworkService
	{
		protected override void setupListeners()
		{
		}

		public void CastFishingRod(ICastFishingRodErrorHandler errorHandler)
		{
			new CastFishingRodSequence(clubPenguinClient, errorHandler).CastFishingRod();
		}

		public void CatchFish(SignedResponse<FishingResult> fish, string winningRewardName)
		{
			APICall<FishingCatchOperation> aPICall = clubPenguinClient.MinigameApi.FishingCatch(fish, winningRewardName);
			aPICall.OnComplete += onFishingRewardGranted;
			aPICall.OnError += handleCPResponseError;
			aPICall.Execute();
		}

		public void GetClassicDoubleGame(Action<string> onGame)
		{
			APICall<GetClassicDoubleGameOperation> aPICall = clubPenguinClient.MinigameApi.GetClassicDoubleGame();
			aPICall.OnResponse += delegate(GetClassicDoubleGameOperation operation, HttpResponse response)
			{
				if (operation.ResponseBody != null)
				{
					onGame(operation.ResponseBody.game);
				}
			};
			aPICall.Execute();
		}

		public void StartClassicMinigame(string game, Action<string> onTicket, Action<bool> onFailed)
		{
			APICall<StartClassicMinigameOperation> aPICall = clubPenguinClient.MinigameApi.StartClassicMinigame(game);
			aPICall.OnResponse += delegate(StartClassicMinigameOperation operation, HttpResponse response)
			{
				if (operation.ResponseBody != null && !string.IsNullOrEmpty(operation.ResponseBody.ticket))
				{
					onTicket(operation.ResponseBody.ticket);
				}
				else
				{
					onFailed(true);
				}
			};
			aPICall.OnError += delegate(StartClassicMinigameOperation operation, HttpResponse response)
			{
				onFailed(canRetry(response));
			};
			aPICall.Execute();
		}

		public void FinishClassicMinigame(string ticket, string game, int coins, Action<int, int, bool> onPaid, Action<bool> onFailed)
		{
			APICall<FinishClassicMinigameOperation> aPICall = clubPenguinClient.MinigameApi.FinishClassicMinigame(ticket, game, coins);
			aPICall.OnResponse += delegate(FinishClassicMinigameOperation operation, HttpResponse response)
			{
				ClassicMinigameFinishResponse result = operation.ResponseBody;
				if (result == null || result.assets == null)
				{
					onFailed(true);
					return;
				}
				Service.Get<EventDispatcher>().DispatchEvent(new RewardServiceEvents.MyAssetsReceived(result.assets));
				onPaid(result.coins, result.earned, result.doubled);
			};
			aPICall.OnError += delegate(FinishClassicMinigameOperation operation, HttpResponse response)
			{
				onFailed(canRetry(response));
			};
			aPICall.Execute();
		}

		// No answer, an expired login, a rate limit or a server fault can pass. Any other refusal is final.
		private static bool canRetry(HttpResponse response)
		{
			int status = (int)response.StatusCode;
			return status <= 0 || status == 401 || status == 408 || status == 412 || status == 429 || status >= 500;
		}

		private void onFishingRewardGranted(FishingCatchOperation fishingCatchOperation, HttpResponse response)
		{
			Service.Get<EventDispatcher>().DispatchEvent(new RewardServiceEvents.RewardsEarned(fishingCatchOperation.Response.rewards.Data.toRewardedUserCollection()));
			clubPenguinClient.GameServer.SendRewardNotification(fishingCatchOperation.Response.rewards);
			handleCPResponse(fishingCatchOperation.Response);
		}
	}
}
