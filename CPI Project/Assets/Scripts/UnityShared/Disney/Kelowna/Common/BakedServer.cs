using System;

namespace Disney.Kelowna.Common
{
	// The six network values the debug menu (Tweaker) writes, as an Online build bakes them from one server URL.
	public sealed class BakedServerValues
	{
		public string GameServerHost;
		public string CPAPIServicehost;
		public string GuestControllerHostUrl;
		public string GuestControllerCDNUrl;
		public string MixAPIHostUrl;
		public string CDN;
	}

	// An Online build carries its server URL (stamped into client_info by Ship). These helpers validate it, map it to the
	// network values and merge it with what the player's prefs already hold.
	public static class BakedServer
	{
		// Null when the URL may be baked, else one sentence. http is allowed only in a build with the debug menu.
		public static string UrlError(string url, bool debugMenu)
		{
			if (string.IsNullOrWhiteSpace(url))
			{
				return "the server URL is missing.";
			}
			Uri uri;
			if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out uri))
			{
				return "the server URL is not an absolute URL: " + url;
			}
			if (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
			{
				return "the server URL must start with https:// (or http:// in a build with the debug menu).";
			}
			if (uri.AbsolutePath != "/" || uri.Query.Length > 0 || uri.Fragment.Length > 0)
			{
				return "the server URL must be just the server, with no path, query or fragment: " + url;
			}
			if (uri.Scheme == Uri.UriSchemeHttp && !debugMenu)
			{
				return "a release build (no debug menu) needs an https:// server URL.";
			}
			return null;
		}

		// Null for a URL UrlError(url, true) refuses.
		public static BakedServerValues Map(string url)
		{
			if (UrlError(url, true) != null)
			{
				return null;
			}
			Uri uri = new Uri(url.Trim(), UriKind.Absolute);
			string root = uri.GetLeftPart(UriPartial.Authority).TrimEnd('/');
			return new BakedServerValues
			{
				GameServerHost = uri.Host,
				CPAPIServicehost = root,
				GuestControllerHostUrl = root,
				GuestControllerCDNUrl = root,
				MixAPIHostUrl = root,
				CDN = root
			};
		}

		// overwrite (debug menu off): the baked values win. Otherwise only empty values are filled, so debug-menu values win.
		public static BakedServerValues Apply(BakedServerValues current, BakedServerValues baked, bool overwrite)
		{
			if (baked == null)
			{
				return current;
			}
			return new BakedServerValues
			{
				GameServerHost = Pick(current.GameServerHost, baked.GameServerHost, overwrite),
				CPAPIServicehost = Pick(current.CPAPIServicehost, baked.CPAPIServicehost, overwrite),
				GuestControllerHostUrl = Pick(current.GuestControllerHostUrl, baked.GuestControllerHostUrl, overwrite),
				GuestControllerCDNUrl = Pick(current.GuestControllerCDNUrl, baked.GuestControllerCDNUrl, overwrite),
				MixAPIHostUrl = Pick(current.MixAPIHostUrl, baked.MixAPIHostUrl, overwrite),
				CDN = Pick(current.CDN, baked.CDN, overwrite)
			};
		}

		private static string Pick(string current, string baked, bool overwrite)
		{
			return overwrite || string.IsNullOrEmpty(current) ? baked : current;
		}
	}
}
