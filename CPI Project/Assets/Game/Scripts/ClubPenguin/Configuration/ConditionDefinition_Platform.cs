using Disney.Kelowna.Common;
using UnityEngine;

namespace ClubPenguin.Configuration
{
	[CreateAssetMenu(menuName = "Conditional/Condition/Platform")]
	public class ConditionDefinition_Platform : ConditionDefinition
	{
		public RuntimePlatform Platform;

		public override bool IsSatisfied()
		{
			// A phone playing the web version gets the phone settings, not the computer ones.
			RuntimePlatform platform = WebPhone.IsPhone ? RuntimePlatform.Android : Application.platform;
			return platform == Platform;
		}
	}
}
