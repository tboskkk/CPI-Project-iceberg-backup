using Disney.Kelowna.Common;
using Disney.MobileNetwork;
using Tweaker.UI;
using UnityEngine;

namespace ClubPenguin.UI
{
	public class TweakerButton : MonoBehaviour
	{
		// A release Online build has no debug menu, so its button would open nothing.
		private void Awake()
		{
			if (!ClientInfo.DebugMenuAllowed(ClientInfo.Instance))
			{
				gameObject.SetActive(false);
			}
		}

		public void OnTweakerButton()
		{
			TweakerConsoleController tweakerConsoleController = Service.Get<TweakerConsoleController>();
			if (!tweakerConsoleController.gameObject.activeSelf)
			{
				tweakerConsoleController.ShowConsole();
			}
		}
	}
}
