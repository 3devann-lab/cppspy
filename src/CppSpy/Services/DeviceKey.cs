using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace CppSpy.App.Services;

public static class DeviceKey
{
	private static ECDsa? _cached;

	private static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CPPSpy");

	private static string PrivateKeyPath => Path.Combine(Dir, "device.key");

	private static string PublicKeyPath => Path.Combine(Dir, "device.pub");

	public static string PublicKeyBase64()
	{
		if (File.Exists(PublicKeyPath))
		{
			try
			{
				return File.ReadAllText(PublicKeyPath).Trim();
			}
			catch (IOException)
			{
			}
		}
		return CreateAndSave().PublicKey;
	}

	public static (long Timestamp, string SignatureBase64) Sign(string username)
	{
		long num = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		byte[] bytes = Encoding.UTF8.GetBytes($"{username}\n{num}");
		byte[] inArray = Load().SignData(bytes, HashAlgorithmName.SHA256);
		return (Timestamp: num, SignatureBase64: Convert.ToBase64String(inArray));
	}

	private static ECDsa Load()
	{
		if (_cached != null)
		{
			return _cached;
		}
		if (File.Exists(PrivateKeyPath))
		{
			try
			{
				byte[] array = ProtectedData.Unprotect(File.ReadAllBytes(PrivateKeyPath), null, DataProtectionScope.CurrentUser);
				ECDsa eCDsa = ECDsa.Create();
				eCDsa.ImportPkcs8PrivateKey(array, out var _);
				_cached = eCDsa;
				return eCDsa;
			}
			catch (Exception ex) when (((ex is CryptographicException || ex is IOException || ex is FormatException) ? 1 : 0) != 0)
			{
			}
		}
		return _cached = CreateAndSave().Ecdsa;
	}

	private static (ECDsa Ecdsa, string PublicKey) CreateAndSave()
	{
		ECDsa eCDsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		byte[] bytes = ProtectedData.Protect(eCDsa.ExportPkcs8PrivateKey(), null, DataProtectionScope.CurrentUser);
		string text = Convert.ToBase64String(eCDsa.ExportSubjectPublicKeyInfo());
		Directory.CreateDirectory(Dir);
		File.WriteAllBytes(PrivateKeyPath, bytes);
		File.WriteAllText(PublicKeyPath, text);
		_cached = eCDsa;
		return (Ecdsa: eCDsa, PublicKey: text);
	}
}
