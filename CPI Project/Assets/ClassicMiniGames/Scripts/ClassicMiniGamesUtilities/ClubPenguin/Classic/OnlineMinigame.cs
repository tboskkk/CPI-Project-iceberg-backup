using ClubPenguin.Net;
using Disney.Kelowna.Common;
using Disney.MobileNetwork;
using System;
using System.Collections;
using UnityEngine;

namespace ClubPenguin.Classic
{
	/// <summary>
	/// One classic minigame played online. Gets a ticket when the game starts and sends the coins with it at the
	/// end. Failed requests are tried again with the same ticket, which the server pays only once, and that carries
	/// on after the player has left the game.
	/// </summary>
	public class OnlineMinigame
	{
		private const int MAX_ATTEMPTS = 40;

		// A request can wait for a new login, so don't rely on it to answer.
		private const float ANSWER_TIMEOUT = 45f;

		private const float LONGEST_RETRY_DELAY = 60f;

		private readonly string game;

		private string ticket;

		private int coinsWon;

		private bool ended;

		private int attempt;

		private bool answered;

		private bool refused;

		/// <summary>Called once, when the server has paid or the coins couldn't be saved.</summary>
		public event Action<OnlineMinigame> Settled;

		public bool IsSettled { get; private set; }

		/// <summary>What the server paid. 0 until settled, and if the coins couldn't be saved.</summary>
		public int CoinsPaid { get; private set; }

		public int CoinsBeforeDoubling { get; private set; }

		public bool WereDoubled { get; private set; }

		public OnlineMinigame(string game)
		{
			this.game = game;
			CoroutineRunner.StartPersistent(run(), this, "OnlineMinigame");
		}

		/// <summary>Sends the coins as won, not doubled. Only the first call counts.</summary>
		public void End(int coins)
		{
			if (!ended)
			{
				coinsWon = Mathf.Max(0, coins);
				ended = true;
			}
		}

		// Waits by real time throughout: the results screen pauses the game, which stops Time.time.
		private IEnumerator run()
		{
			IMinigameService service = Service.Get<INetworkServicesManager>().MinigameService;
			for (int i = 0; ticket == null; i++)
			{
				if (i == MAX_ATTEMPTS || refused)
				{
					settle("no ticket");
					yield break;
				}
				float resume = Time.realtimeSinceStartup + retryDelay(i);
				while (ticket == null && Time.realtimeSinceStartup < resume)
				{
					yield return null;
				}
				if (ticket != null)
				{
					break;
				}
				int current = beginAttempt();
				service.StartClassicMinigame(game, onTicket, (bool canRetry) => onFailed(current, canRetry));
				float giveUp = Time.realtimeSinceStartup + ANSWER_TIMEOUT;
				while (!answered && Time.realtimeSinceStartup < giveUp)
				{
					yield return null;
				}
			}
			while (!ended)
			{
				yield return null;
			}
			refused = false;
			for (int i = 0; !IsSettled; i++)
			{
				if (i == MAX_ATTEMPTS || refused)
				{
					settle("the server didn't accept them");
					yield break;
				}
				float resume = Time.realtimeSinceStartup + retryDelay(i);
				while (!IsSettled && Time.realtimeSinceStartup < resume)
				{
					yield return null;
				}
				if (IsSettled)
				{
					break;
				}
				int current = beginAttempt();
				service.FinishClassicMinigame(ticket, game, coinsWon, onPaid, (bool canRetry) => onFailed(current, canRetry));
				float giveUp = Time.realtimeSinceStartup + ANSWER_TIMEOUT;
				while (!answered && Time.realtimeSinceStartup < giveUp)
				{
					yield return null;
				}
			}
		}

		private static float retryDelay(int attemptsMade)
		{
			return attemptsMade == 0 ? 0f : Mathf.Min(LONGEST_RETRY_DELAY, Mathf.Pow(2f, attemptsMade));
		}

		private int beginAttempt()
		{
			answered = false;
			return ++attempt;
		}

		// A good answer counts even if it comes after its attempt was given up on.
		private void onTicket(string newTicket)
		{
			if (ticket == null)
			{
				ticket = newTicket;
				answered = true;
			}
		}

		private void onPaid(int paid, int beforeDoubling, bool doubled)
		{
			if (!IsSettled)
			{
				CoinsPaid = paid;
				CoinsBeforeDoubling = beforeDoubling;
				WereDoubled = doubled;
				answered = true;
				settle(null);
			}
		}

		private void onFailed(int failedAttempt, bool canRetry)
		{
			if (failedAttempt == attempt)
			{
				refused = !canRetry;
				answered = true;
			}
		}

		private void settle(string problem)
		{
			if (problem != null)
			{
				Debug.LogError("Coins from " + game + " were not saved: " + problem);
			}
			IsSettled = true;
			if (Settled != null)
			{
				Settled(this);
			}
		}
	}
}
