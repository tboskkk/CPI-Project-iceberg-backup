namespace ClubPenguin
{
	public enum SceneAudioStep
	{
		Skip,
		Load
	}

	// The decisions behind room music that may have to be downloaded, kept pure so they can be checked without a running game.
	public static class SceneAudioPolicy
	{
		// How long a room transition waits for the room's audio prefab before it goes on with the fallback track.
		public const float FallbackAfterSeconds = 0.5f;

		// Embedded core audio: the Boardwalk prefab holds a listener for its "Evergreen" track.
		public const string FallbackKey = "Audio/Boardwalk/Audio.Boardwalk";

		public const string FallbackEvent = "MUS/Global/Evergreen";

		public static SceneAudioStep Decide(bool hasDefinition, bool keyInManifest)
		{
			return hasDefinition && keyInManifest ? SceneAudioStep.Load : SceneAudioStep.Skip;
		}

		public static bool ShouldStartFallback(float waitedSeconds, bool loaded, bool failed, bool fallbackStarted)
		{
			if (loaded || fallbackStarted)
			{
				return false;
			}
			return failed || waitedSeconds >= FallbackAfterSeconds;
		}

		// A result that arrives after the player has left the room must not start that room's music.
		public static bool ShouldKeepResult(bool roomStillCurrent)
		{
			return roomStillCurrent;
		}
	}
}
