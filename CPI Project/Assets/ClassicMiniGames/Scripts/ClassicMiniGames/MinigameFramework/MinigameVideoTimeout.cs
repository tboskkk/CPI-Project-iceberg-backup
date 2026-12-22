using System;
using UnityEngine;
using UnityEngine.Video;

namespace MinigameFramework
{
	/// <summary>Gives up on a video that doesn't load, doesn't start or gets stuck, so the game never waits for it.</summary>
	public class MinigameVideoTimeout : MonoBehaviour
	{
		private const float TIMEOUT = 8f;

		// One long frame, such as coming back to a hidden browser tab, isn't the video's fault.
		private const float LONGEST_FRAME = 0.25f;

		private VideoPlayer m_player;

		private Action m_onTimeout;

		private double m_lastTime;

		private float m_waited;

		public static void Watch(VideoPlayer _player, Action _onTimeout)
		{
			MinigameVideoTimeout timeout = _player.gameObject.AddComponent<MinigameVideoTimeout>();
			timeout.m_player = _player;
			timeout.m_onTimeout = _onTimeout;
			timeout.m_lastTime = _player.time;
		}

		private void Update()
		{
			Tick(m_player.time, Time.unscaledDeltaTime);
		}

		internal void Tick(double _videoTime, float _frameTime)
		{
			if (m_onTimeout == null)
			{
				return;
			}
			if (_videoTime != m_lastTime)
			{
				m_lastTime = _videoTime;
				m_waited = 0f;
				return;
			}
			m_waited += Mathf.Min(_frameTime, LONGEST_FRAME);
			if (m_waited >= TIMEOUT)
			{
				Debug.LogWarning("Skipped a minigame video that didn't play: " + base.gameObject.name);
				Action onTimeout = m_onTimeout;
				m_onTimeout = null;
				onTimeout();
			}
		}
	}
}
