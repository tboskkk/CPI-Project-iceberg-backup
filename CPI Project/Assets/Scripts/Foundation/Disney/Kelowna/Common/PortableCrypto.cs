using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Digests;
using Org.BouncyCastle.Crypto.Encodings;
using Org.BouncyCastle.Crypto.Engines;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Macs;
using Org.BouncyCastle.Crypto.Modes;
using Org.BouncyCastle.Crypto.Paddings;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Security;
using Org.BouncyCastle.Utilities;
using System;
using System.Security.Cryptography;

namespace Disney.Kelowna.Common
{
	// The browser's .NET runtime has no MD5 ("Cryptography_UnknownHashAlgorithm, MD5") and no RSA, and AES isn't certain. On
	// WebGL these come from BouncyCastle, which is plain C#; everywhere else the system classes are used as before. Results
	// are identical.
	public static class PortableCrypto
	{
		public static MD5 CreateMD5()
		{
#if UNITY_WEBGL && !UNITY_EDITOR
			return new ManagedMD5();
#else
			return MD5.Create();
#endif
		}

		// CBC with PKCS#7 padding, the defaults and all the client uses.
		public static Aes CreateAes()
		{
#if UNITY_WEBGL && !UNITY_EDITOR
			return new ManagedAes();
#else
			return Aes.Create();
#endif
		}

		public static byte[] HmacMD5(byte[] key, byte[] data)
		{
#if UNITY_WEBGL && !UNITY_EDITOR
			return ManagedHmacMD5(key, data);
#else
			using (HMACMD5 hmac = new HMACMD5(key))
			{
				return hmac.ComputeHash(data);
			}
#endif
		}

		public static byte[] ManagedHmacMD5(byte[] key, byte[] data)
		{
			HMac hmac = new HMac(new MD5Digest());
			hmac.Init(new KeyParameter(key));
			hmac.BlockUpdate(data, 0, data.Length);
			byte[] result = new byte[hmac.GetMacSize()];
			hmac.DoFinal(result, 0);
			return result;
		}
	}

	public sealed class ManagedMD5 : MD5
	{
		private readonly MD5Digest digest = new MD5Digest();

		public override void Initialize()
		{
			digest.Reset();
		}

		protected override void HashCore(byte[] array, int ibStart, int cbSize)
		{
			digest.BlockUpdate(array, ibStart, cbSize);
		}

		protected override byte[] HashFinal()
		{
			byte[] result = new byte[digest.GetDigestSize()];
			digest.DoFinal(result, 0);
			return result;
		}
	}

	public sealed class ManagedAes : Aes
	{
		public override ICryptoTransform CreateEncryptor(byte[] key, byte[] iv)
		{
			return createTransform(true, key, iv);
		}

		public override ICryptoTransform CreateDecryptor(byte[] key, byte[] iv)
		{
			return createTransform(false, key, iv);
		}

		public override void GenerateKey()
		{
			Key = randomBytes(KeySize / 8);
		}

		public override void GenerateIV()
		{
			IV = randomBytes(BlockSize / 8);
		}

		private ICryptoTransform createTransform(bool encrypt, byte[] key, byte[] iv)
		{
			if (Mode != CipherMode.CBC || Padding != PaddingMode.PKCS7)
			{
				throw new NotSupportedException("ManagedAes only does CBC with PKCS7 padding.");
			}
			return new Transform(encrypt, key, iv);
		}

		private static byte[] randomBytes(int count)
		{
			byte[] bytes = new byte[count];
			using (RandomNumberGenerator random = RandomNumberGenerator.Create())
			{
				random.GetBytes(bytes);
			}
			return bytes;
		}

		private sealed class Transform : ICryptoTransform
		{
			private const int BlockBytes = 16;

			private readonly PaddedBufferedBlockCipher cipher = new PaddedBufferedBlockCipher(new CbcBlockCipher(new AesEngine()), new Pkcs7Padding());

			public int InputBlockSize => BlockBytes;

			public int OutputBlockSize => BlockBytes;

			public bool CanTransformMultipleBlocks => true;

			public bool CanReuseTransform => true;

			public Transform(bool encrypt, byte[] key, byte[] iv)
			{
				cipher.Init(encrypt, new ParametersWithIV(new KeyParameter(key), iv));
			}

			// May hold the last block back until the final call: only then is it known to carry the padding.
			public int TransformBlock(byte[] inputBuffer, int inputOffset, int inputCount, byte[] outputBuffer, int outputOffset)
			{
				return cipher.ProcessBytes(inputBuffer, inputOffset, inputCount, outputBuffer, outputOffset);
			}

			public byte[] TransformFinalBlock(byte[] inputBuffer, int inputOffset, int inputCount)
			{
				try
				{
					return cipher.DoFinal(inputBuffer, inputOffset, inputCount);
				}
				catch (CryptoException e)
				{
					throw new CryptographicException(e.Message, e);
				}
			}

			public void Dispose()
			{
			}
		}
	}

	// RSA with PKCS#1 v1.5 padding, which is what the servers use to send the session keys.
	public static class ManagedRsa
	{
		// The size RSACryptoServiceProvider picks by default.
		private const int KeyBits = 1024;

		public static RSAParameters GenerateKeypair()
		{
			RsaKeyPairGenerator generator = new RsaKeyPairGenerator();
			generator.Init(new RsaKeyGenerationParameters(Org.BouncyCastle.Math.BigInteger.ValueOf(65537), new SecureRandom(), KeyBits, 100));
			RsaPrivateCrtKeyParameters key = (RsaPrivateCrtKeyParameters)generator.GenerateKeyPair().Private;
			// RSAParameters wants fixed lengths: a value with leading zeros must keep them.
			int full = KeyBits / 8;
			int half = KeyBits / 16;
			return new RSAParameters
			{
				Modulus = BigIntegers.AsUnsignedByteArray(full, key.Modulus),
				Exponent = BigIntegers.AsUnsignedByteArray(key.PublicExponent),
				D = BigIntegers.AsUnsignedByteArray(full, key.Exponent),
				P = BigIntegers.AsUnsignedByteArray(half, key.P),
				Q = BigIntegers.AsUnsignedByteArray(half, key.Q),
				DP = BigIntegers.AsUnsignedByteArray(half, key.DP),
				DQ = BigIntegers.AsUnsignedByteArray(half, key.DQ),
				InverseQ = BigIntegers.AsUnsignedByteArray(half, key.QInv)
			};
		}

		public static byte[] Encrypt(byte[] plaintext, RSAParameters publicKey)
		{
			return Process(true, plaintext, new RsaKeyParameters(false, Number(publicKey.Modulus), Number(publicKey.Exponent)));
		}

		public static byte[] Decrypt(byte[] ciphertext, RSAParameters privateKey)
		{
			return Process(false, ciphertext, new RsaPrivateCrtKeyParameters(
				Number(privateKey.Modulus), Number(privateKey.Exponent), Number(privateKey.D),
				Number(privateKey.P), Number(privateKey.Q),
				Number(privateKey.DP), Number(privateKey.DQ), Number(privateKey.InverseQ)));
		}

		private static byte[] Process(bool encrypt, byte[] data, ICipherParameters key)
		{
			try
			{
				Pkcs1Encoding cipher = new Pkcs1Encoding(new RsaBlindedEngine());
				cipher.Init(encrypt, key);
				return cipher.ProcessBlock(data, 0, data.Length);
			}
			catch (CryptoException e)
			{
				// What RSACryptoServiceProvider throws, so callers handle both the same way.
				throw new CryptographicException(e.Message, e);
			}
		}

		private static Org.BouncyCastle.Math.BigInteger Number(byte[] bigEndian)
		{
			return new Org.BouncyCastle.Math.BigInteger(1, bigEndian);
		}
	}
}
