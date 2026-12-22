using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using DevonLocalization.Core;
using Disney.Kelowna.Common;
using UnityEditor;
using UnityEngine;

// Headless checks that the WebGL replacements give the same results as the system classes:
//   tools/iceberg-checks.sh WebGLStartupChecks
// Passes only when the log says "CHECKS DONE failures=0". Failures are logged as "CHECK FAILED: ...".
public static class WebGLStartupChecks
{
	private static int failures;

	private static void Check(bool ok, string what)
	{
		Debug.Log((ok ? "CHECK OK: " : "CHECK FAILED: ") + what);
		if (!ok) failures++;
	}

	public static void Run()
	{
		failures = 0;
		try
		{
			Md5();
			AesCbc();
			Rsa();
			Cultures();
		}
		catch (Exception e)
		{
			Debug.LogException(e);
			failures++;
		}
		Debug.Log("CHECKS DONE failures=" + failures);
		if (Application.isBatchMode) EditorApplication.Exit(failures == 0 ? 0 : 1);
	}

	private static byte[] Bytes(int length)
	{
		return Enumerable.Range(0, length).Select(i => (byte)(i * 31 + length)).ToArray();
	}

	private static void Md5()
	{
		using (MD5 system = MD5.Create())
		using (MD5 managed = new ManagedMD5())
		{
			string abc = BitConverter.ToString(managed.ComputeHash(Encoding.UTF8.GetBytes("abc"))).Replace("-", "").ToLowerInvariant();
			Check(abc == "900150983cd24fb0d6963f7d28e17f72", "MD5 of abc is the RFC 1321 value");
			// One instance for every length: this also shows it resets between hashes, as the shared static hashers need.
			Check(Enumerable.Range(0, 200).All(n => system.ComputeHash(Bytes(n)).SequenceEqual(managed.ComputeHash(Bytes(n)))), "managed MD5 matches the system one for 0 to 199 bytes");
		}
		bool same = true;
		foreach (int keyLength in new[] { 1, 16, 64, 65, 100 })
		{
			using (HMACMD5 hmac = new HMACMD5(Bytes(keyLength)))
			{
				same &= hmac.ComputeHash(Bytes(77)).SequenceEqual(PortableCrypto.ManagedHmacMD5(Bytes(keyLength), Bytes(77)));
			}
		}
		Check(same, "managed HMAC-MD5 matches the system one");
	}

	private static byte[] ThroughStream(ICryptoTransform transform, byte[] data)
	{
		using (MemoryStream output = new MemoryStream())
		using (CryptoStream stream = new CryptoStream(new MemoryStream(data), transform, CryptoStreamMode.Read))
		{
			stream.CopyTo(output);
			return output.ToArray();
		}
	}

	private static void AesCbc()
	{
		using (Aes system = Aes.Create())
		using (Aes managed = new ManagedAes())
		{
			system.Key = managed.Key = Bytes(32);
			system.IV = managed.IV = Bytes(16);
			bool blocks = true;
			bool streams = true;
			// Every length around a block edge, where padding goes wrong.
			for (int n = 0; n < 100; n++)
			{
				byte[] plain = Bytes(n);
				byte[] expected = system.CreateEncryptor().TransformFinalBlock(plain, 0, n);
				blocks &= managed.CreateEncryptor().TransformFinalBlock(plain, 0, n).SequenceEqual(expected);
				blocks &= managed.CreateDecryptor().TransformFinalBlock(expected, 0, expected.Length).SequenceEqual(plain);
				streams &= ThroughStream(managed.CreateEncryptor(), plain).SequenceEqual(expected);
				streams &= ThroughStream(managed.CreateDecryptor(), expected).SequenceEqual(plain);
			}
			Check(blocks, "managed AES matches the system one for 0 to 99 bytes");
			Check(streams, "managed AES works through a CryptoStream, as saved settings use it");
			byte[] damaged = system.CreateEncryptor().TransformFinalBlock(Bytes(20), 0, 20);
			bool threw = false;
			try { managed.CreateDecryptor().TransformFinalBlock(damaged, 0, 17); } catch (CryptographicException) { threw = true; }
			Check(threw, "damaged data throws CryptographicException");
		}
		using (Aes fresh = new ManagedAes())
		{
			Check(fresh.Key.Length == 32 && fresh.IV.Length == 16, "managed AES makes its own key and IV");
		}
	}

	private static void Rsa()
	{
		byte[] sessionKey = Bytes(32);
		System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
		RSAParameters managedKey = ManagedRsa.GenerateKeypair();
		Debug.Log("Managed RSA key generated in " + watch.ElapsedMilliseconds + " ms (slower in a browser)");
		using (RSACryptoServiceProvider system = new RSACryptoServiceProvider())
		{
			RSAParameters systemKey = system.ExportParameters(true);
			Check(managedKey.Modulus.Length == systemKey.Modulus.Length, "the managed key is the size the system makes");
			Check(ManagedRsa.Decrypt(system.Encrypt(sessionKey, false), systemKey).SequenceEqual(sessionKey), "managed RSA decrypts what the system encrypted");
			Check(system.Decrypt(ManagedRsa.Encrypt(sessionKey, systemKey), false).SequenceEqual(sessionKey), "the system decrypts what managed RSA encrypted");
			system.ImportParameters(managedKey);
			Check(ManagedRsa.Decrypt(system.Encrypt(sessionKey, false), managedKey).SequenceEqual(sessionKey), "the system accepts a managed key");
		}
		bool threw = false;
		try { ManagedRsa.Decrypt(new byte[128], managedKey); } catch (CryptographicException) { threw = true; }
		Check(threw, "bad ciphertext throws CryptographicException");
	}

	private static void Cultures()
	{
		Check(LocalizationLanguage.CultureOrInvariant("en-US").Name == "en-US", "a known culture is used where the runtime has it");
		Check(LocalizationLanguage.CultureOrInvariant("not a culture").Equals(CultureInfo.InvariantCulture), "an unavailable culture falls back to the invariant one");
	}
}
