using ClubPenguin.Net.Domain;
using System;

namespace ClubPenguin.Net
{
	public interface IMinigameService : INetworkService
	{
		void CastFishingRod(ICastFishingRodErrorHandler errorHandler);

		void CatchFish(SignedResponse<FishingResult> fish, string winningRewardName);

		/// <summary>Asks which classic minigame pays double today. onGame isn't called if the server doesn't answer.</summary>
		void GetClassicDoubleGame(Action<string> onGame);

		/// <summary>Gets the ticket for a classic minigame. onFailed says whether trying again could work.</summary>
		void StartClassicMinigame(string game, Action<string> onTicket, Action<bool> onFailed);

		/// <summary>
		/// Pays a classic minigame's coins and updates the player's balance. onPaid gets the coins paid, the coins
		/// before doubling and whether they were doubled. onFailed says whether trying again could work.
		/// </summary>
		void FinishClassicMinigame(string ticket, string game, int coins, Action<int, int, bool> onPaid, Action<bool> onFailed);
	}
}
