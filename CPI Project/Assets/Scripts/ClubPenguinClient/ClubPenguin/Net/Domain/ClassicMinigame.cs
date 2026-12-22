namespace ClubPenguin.Net.Domain
{
	public class ClassicDoubleGameResponse
	{
		public string game;
	}

	public class ClassicMinigameStartRequest
	{
		public string game;
	}

	public class ClassicMinigameStartResponse
	{
		public string ticket;

		public bool doubled;
	}

	public class ClassicMinigameFinishRequest
	{
		public string ticket;

		public string game;

		// As won in the game. The server doubles them.
		public int coins;
	}

	public class ClassicMinigameFinishResponse
	{
		// What was paid, and that before doubling.
		public int coins;

		public int earned;

		public bool doubled;

		public PlayerAssets assets;
	}
}
