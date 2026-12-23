using System;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace Disney.Kelowna.Common
{
	// The web version is one build for computers and phones, so what is decided at compile time for Android and iOS has to
	// be decided here while it runs. Always false outside a web build.
	public static class WebPhone
	{
#if UNITY_WEBGL && !UNITY_EDITOR
		[DllImport("__Internal")]
		private static extern int WebPhone_IsPhone();

		[DllImport("__Internal")]
		private static extern float WebPhone_KeyboardFraction();

		// A phone or a tablet.
		public static readonly bool IsPhone = WebPhone_IsPhone() != 0;

		public static float KeyboardFraction
		{
			get { return WebPhone_KeyboardFraction(); }
		}
#else
		public static bool IsPhone
		{
			get { return false; }
		}

		public static float KeyboardFraction
		{
			get { return 0f; }
		}
#endif

		// A web build's manifest names the landscape title screen. Phones show the portrait one, which is in the pack with
		// "portrait" in its name instead. Any other line comes back unchanged.
		public static string PortraitManifestLine(string line)
		{
			if (line.StartsWith("bundle:", StringComparison.Ordinal))
			{
				return line.Replace("-landscape?", "-portrait?");
			}
			if (line.StartsWith("asset:", StringComparison.Ordinal) && line.IndexOf("?dl=bundle:", StringComparison.Ordinal) > 0 && line.IndexOf("/resources_landscape", StringComparison.Ordinal) > 0)
			{
				return line.Replace("-landscape&", "-portrait&").Replace("/resources_landscape", "/resources_portrait");
			}
			return line;
		}
	}
}
