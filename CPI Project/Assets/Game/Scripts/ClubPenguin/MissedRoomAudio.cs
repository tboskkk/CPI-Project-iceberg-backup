using System;
using System.Collections.Generic;
using EventAction = global::Fabric.EventAction;
using EventManager = global::Fabric.EventManager;
using EventStatus = global::Fabric.EventStatus;
using FabricEvent = global::Fabric.Event;

namespace ClubPenguin
{
	// A room starts its music and ambience by posting events when it loads. When the room's audio is still downloading nothing
	// listens to them and Fabric drops them, so the room would stay quiet once the audio is there. This keeps the ones that were
	// dropped, less those stopped again since, and posts them when the audio has arrived.
	public class MissedRoomAudio
	{
		private const int MaxEvents = 200;

		// Looping sounds and their mix. Effects and voices belong to a moment that has passed.
		private static readonly string[] prefixes = { "MUS/", "AMB/", "MIX/" };

		private readonly List<FabricEvent> missed = new List<FabricEvent>();

		private readonly List<bool> hadParent = new List<bool>();

		private bool recording;

		public int Count
		{
			get { return missed.Count; }
		}

		public void Begin()
		{
			Cancel();
			recording = true;
			EventManager.OnLogEvent += OnEventPosted;
		}

		public void Cancel()
		{
			if (recording)
			{
				EventManager.OnLogEvent -= OnEventPosted;
			}
			recording = false;
			missed.Clear();
			hadParent.Clear();
		}

		// Ends the recording and hands every event whose object still exists to post, in the order they were first missed.
		public void Replay(Action<FabricEvent> post)
		{
			List<FabricEvent> events = new List<FabricEvent>();
			for (int i = 0; i < missed.Count; i++)
			{
				if (!hadParent[i] || missed[i].parentGameObject != null)
				{
					events.Add(missed[i]);
				}
			}
			Cancel();
			foreach (FabricEvent missedEvent in events)
			{
				post(missedEvent);
			}
		}

		private void OnEventPosted(FabricEvent posted)
		{
			if (IsMissed(posted._eventName, posted.eventStatus))
			{
				Record(posted);
			}
		}

		// Fabric reuses the event it reports, so a copy is kept.
		public void Record(FabricEvent unheard)
		{
			if (!ShouldKeep(unheard._eventName))
			{
				return;
			}
			bool stops = unheard.EventAction == EventAction.StopSound || unheard.EventAction == EventAction.StopAll;
			for (int i = missed.Count - 1; i >= 0; i--)
			{
				if (missed[i]._eventName != unheard._eventName)
				{
					continue;
				}
				bool sameObject = missed[i].parentGameObject == unheard.parentGameObject;
				if ((stops && (sameObject || unheard.parentGameObject == null)) || (sameObject && missed[i].EventAction == unheard.EventAction && Equals(missed[i]._parameter, unheard._parameter)))
				{
					missed.RemoveAt(i);
					hadParent.RemoveAt(i);
				}
			}
			if (stops || missed.Count >= MaxEvents)
			{
				return;
			}
			FabricEvent copy = new FabricEvent();
			copy.Copy(unheard);
			copy._delay = 0f;
			copy._delayTimer = 0f;
			missed.Add(copy);
			hadParent.Add(unheard.parentGameObject != null);
		}

		// The starter hears the world music being turned down or up, but the room's own music, still on its way, does not.
		public static bool IsMissed(string eventName, EventStatus status)
		{
			return status == EventStatus.Failed_No_Listeners || (eventName != null && eventName.StartsWith("MIX/MusicWorld", StringComparison.Ordinal));
		}

		public static bool ShouldKeep(string eventName)
		{
			if (string.IsNullOrEmpty(eventName) || eventName.IndexOf("Stinger", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				return false;
			}
			foreach (string prefix in prefixes)
			{
				if (eventName.StartsWith(prefix, StringComparison.Ordinal))
				{
					return true;
				}
			}
			return false;
		}
	}
}
