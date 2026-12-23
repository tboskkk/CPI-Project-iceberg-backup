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
