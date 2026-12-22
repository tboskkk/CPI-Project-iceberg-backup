using Disney.Kelowna.Common;
using UnityEngine;
using UnityEngine.Video;

namespace MinigameFramework
{
	/// <summary>
	/// A minigame's video, by the path of its clip. Browsers can only play video from a URL, so web builds use the copy
	/// WebGLMinigameVideos puts next to the page. Everything else plays the clip in the game's pack.
	/// </summary>
	public class MinigameVideo
	{
		public const string WEB_FOLDER = "MinigameVideos";

		private VideoClip m_clip;

		private string m_url;

		/// <summary>Null if there is no such video.</summary>
		public static MinigameVideo Find(string _path)
		{
#if UNITY_WEBGL && !UNITY_EDITOR
			return new MinigameVideo { m_url = WebUrl(Application.streamingAssetsPath, _path) };
#else
			VideoClip clip = MinigameAssets.Load<VideoClip>(_path);
			return (clip == null) ? null : new MinigameVideo { m_clip = clip };
#endif
		}

		public static string WebUrl(string _streamingAssets, string _path)
		{
			return _streamingAssets.TrimEnd('/') + "/" + WEB_FOLDER + "/" + _path + ".webm";
		}

		public void SetOn(VideoPlayer _player)
		{
			if (m_url != null)
			{
				_player.source = VideoSource.Url;
				_player.url = m_url;
			}
			else
			{
				_player.source = VideoSource.VideoClip;
				_player.clip = m_clip;
			}
		}

		/// <summary>Plays the sound at full volume. Browsers can't send it through an AudioSource.</summary>
		public static void SetAudio(VideoPlayer _player)
		{
			_player.controlledAudioTrackCount = 1;
			_player.EnableAudioTrack(0, true);
#if UNITY_WEBGL && !UNITY_EDITOR
			_player.audioOutputMode = VideoAudioOutputMode.Direct;
			_player.SetDirectAudioVolume(0, AudioListener.volume);
#else
			AudioSource audioSource = _player.gameObject.AddComponent<AudioSource>();
			audioSource.playOnAwake = false;
			_player.audioOutputMode = VideoAudioOutputMode.AudioSource;
			_player.SetTargetAudioSource(0, audioSource);
#endif
		}
	}
}
