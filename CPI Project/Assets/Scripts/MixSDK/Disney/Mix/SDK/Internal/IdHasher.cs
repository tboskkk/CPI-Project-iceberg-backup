using System;
using System.Security.Cryptography;
using System.Text;
using Unity.Scripting.LifecycleManagement;

namespace Disney.Mix.SDK.Internal
{
	[NoAutoStaticsCleanup]
	public static class IdHasher
	{
		private static readonly HashAlgorithm hashAlgorithm = Disney.Kelowna.Common.PortableCrypto.CreateMD5();

		public static string HashId(string id)
		{
			byte[] bytes = Encoding.UTF8.GetBytes(id);
			byte[] inArray = hashAlgorithm.ComputeHash(bytes);
			return Convert.ToBase64String(inArray);
		}
	}
}
