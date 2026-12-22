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

		// The starters: small prefabs in Resources with one of the room's own songs, so a room whose audio is still downloading
		// (or can't be) isn't silent. They load with Resources.Load, which works whatever state the content system is in.
		public static readonly string[] StarterRooms = { "Town", "Beach", "Boardwalk" };

		public const string DefaultStarterRoom = "Boardwalk";

		public static string StarterRoomFor(string scene)
		{
			return System.Array.IndexOf(StarterRooms, scene) >= 0 ? scene : DefaultStarterRoom;
		}

		public static string FallbackResourceFor(string scene)
		{
			return "Audio/Starter/Audio.Starter." + StarterRoomFor(scene);
		}

		public static string FallbackEventFor(string scene)
		{
			return "MUS/Starter/" + StarterRoomFor(scene);
		}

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
