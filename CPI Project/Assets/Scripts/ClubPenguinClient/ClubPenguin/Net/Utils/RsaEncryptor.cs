using System.Security.Cryptography;

namespace ClubPenguin.Net.Utils
{
	public static class RsaEncryptor
	{
		public static RSAParameters GenerateKeypair()
		{
#if UNITY_WEBGL && !UNITY_EDITOR
			return Disney.Kelowna.Common.ManagedRsa.GenerateKeypair();
#else
			using (RSACryptoServiceProvider rSACryptoServiceProvider = new RSACryptoServiceProvider())
			{
				return rSACryptoServiceProvider.ExportParameters(true);
			}
#endif
		}

		public static byte[] Encrypt(byte[] plaintext, RSAParameters publicKey)
		{
#if UNITY_WEBGL && !UNITY_EDITOR
			return Disney.Kelowna.Common.ManagedRsa.Encrypt(plaintext, publicKey);
#else
			using (RSACryptoServiceProvider rSACryptoServiceProvider = new RSACryptoServiceProvider())
			{
				rSACryptoServiceProvider.ImportParameters(publicKey);
				return rSACryptoServiceProvider.Encrypt(plaintext, false);
			}
#endif
		}

		public static byte[] Decrypt(byte[] ciphertext, RSAParameters privateKey)
		{
#if UNITY_WEBGL && !UNITY_EDITOR
			return Disney.Kelowna.Common.ManagedRsa.Decrypt(ciphertext, privateKey);
#else
			using (RSACryptoServiceProvider rSACryptoServiceProvider = new RSACryptoServiceProvider())
			{
				rSACryptoServiceProvider.ImportParameters(privateKey);
				return rSACryptoServiceProvider.Decrypt(ciphertext, false);
			}
#endif
		}
	}
}
