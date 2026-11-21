namespace ClubPenguin.Net
{
	// Set when the game server sends party.refetch (the party schedule changed). The party controller
	// lives in a later assembly, so it polls this flag instead of being called from the network thread.
	public static class PartyRefetchSignal
	{
		private static volatile bool pending;

		public static void Raise()
		{
			pending = true;
		}

		// True once per Raise; the flag is cleared by the call that sees it.
		public static bool Take()
		{
			if (!pending)
			{
				return false;
			}
			pending = false;
			return true;
		}
	}
}
