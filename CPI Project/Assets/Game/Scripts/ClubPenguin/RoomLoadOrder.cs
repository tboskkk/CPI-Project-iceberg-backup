using System;
using System.Collections;
using UnityEngine.SceneManagement;

namespace ClubPenguin
{
	// A room loaded in Single mode unloads every scene that finished before it. Its extra scenes (party decorations) often
	// come from a small pack and can finish first, so they may only start loading once the room itself is in.
	public static class RoomLoadOrder
	{
		public static bool ExtraScenesWait(LoadSceneMode roomMode)
		{
			return roomMode == LoadSceneMode.Single;
		}

		// A room can't open without itself and the scenes in its own list (an igloo's base). What only a party adds is
		// decoration: when that can't be downloaded the room opens without it.
		public static bool RoomNeeds(string room, string[] ownScenes, string scene)
		{
			return scene == room || (ownScenes != null && Array.IndexOf(ownScenes, scene) >= 0);
		}

		// roomDone must also turn true when the room fails to load.
		public static IEnumerator WaitForRoom(LoadSceneMode roomMode, Func<bool> roomDone, Action whileWaiting)
		{
			while (ExtraScenesWait(roomMode) && !roomDone())
			{
				whileWaiting();
				yield return null;
			}
		}
	}
}
