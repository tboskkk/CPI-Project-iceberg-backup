using System;
using System.Collections.Generic;
using System.Globalization;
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
